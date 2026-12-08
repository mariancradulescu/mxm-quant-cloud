"""Fail-closed OAuth pair lifecycle, independent of any broker/network implementation.

No CLI entrypoint or live refresh wiring. A caller must supply protected storage
and the official one-shot refresh adapter only after separate writeback proof.
The public receipt contains generation and outcome, never token material.
"""
from dataclasses import dataclass,field
import json
import re
from typing import Callable

SCHEMA="MXM_OAUTH_PAIR_TRANSACTION_V1"
READY="READY"
IN_FLIGHT="ROTATION_IN_FLIGHT"
GENERATION=re.compile(r"^[A-Za-z0-9_-]{1,80}$")

class PairFailure(RuntimeError):pass

def need(v,code):
    if not v:raise PairFailure(code)

@dataclass(frozen=True)
class Pair:
    generation:str
    state:str
    access:str=field(repr=False)
    refresh:str=field(repr=False)
    next_generation:str|None=None

    def __post_init__(self):
        need(isinstance(self.generation,str) and bool(GENERATION.fullmatch(self.generation)),"PAIR_GENERATION")
        need(self.state in (READY,IN_FLIGHT),"PAIR_STATE")
        need(all(isinstance(x,str) and bool(x.strip()) for x in (self.access,self.refresh)),"PAIR_EMPTY")
        need((self.state==READY and self.next_generation is None) or
            (self.state==IN_FLIGHT and isinstance(self.next_generation,str) and
             bool(GENERATION.fullmatch(self.next_generation)) and self.generation!=self.next_generation),"PAIR_TRANSITION")

    def encode(self):
        return json.dumps(dict(schema=SCHEMA,generation=self.generation,state=self.state,
            accessToken=self.access,refreshToken=self.refresh,nextGeneration=self.next_generation),
            sort_keys=True,separators=(",",":"))

    @staticmethod
    def decode(text):
        def unique(rows):
            result={}
            for k,v in rows:
                need(k not in result,"PAIR_DUPLICATE_KEY")
                result[k]=v
            return result
        try:
            x=json.loads(text,object_pairs_hook=unique)
            need(isinstance(x,dict) and set(x)=={"schema","generation","state","accessToken","refreshToken","nextGeneration"} and x["schema"]==SCHEMA,"PAIR_SCHEMA")
            return Pair(x["generation"],x["state"],x["accessToken"],x["refreshToken"],x["nextGeneration"])
        except PairFailure:raise
        except Exception:raise PairFailure("PAIR_PARSE") from None

    def require_ready(self):
        need(self.state==READY,"PAIR_ROTATION_UNRESOLVED")
        return self

@dataclass(frozen=True)
class WritebackProof:
    environment:str
    dummy_written:bool
    separate_job_readback_exact:bool
    dummy_removed:bool
    same_writer_revalidated:bool

    def require(self):
        need(self.environment=="mxm-r3-pepperstone-v1" and self.dummy_written is True and
            self.separate_job_readback_exact is True and self.dummy_removed is True and
            self.same_writer_revalidated is True,"DURABLE_WRITER_NOT_PROVEN")

def stage_intent(current,new_generation,proof,write_pair):
    """Persist old pair + intent before *any* irreversible provider action.
    No refresh in this stage. Read back the stored intent in a fresh job.
    """
    proof.require();current.require_ready()
    staged=Pair(current.generation,IN_FLIGHT,current.access,current.refresh,new_generation)
    try:write_pair(staged.encode())
    except Exception:raise PairFailure("INTENT_WRITE_UNCONFIRMED_NO_REFRESH") from None
    return staged

def execute_staged(stored_intent,expected_generation,proof,claim_once,refresh_once,write_pair,*,same_value_write_attempts=1):
    """Run exactly one staged attempt in a protected serial owner run.
    claim_once must durably reject any second attempt for this generation.
    No second provider call on timeout, rejected/unknown response or write error.
    If save raises, caller must retain the returned pair in protected memory
    until same-value write is confirmed, or stop as unresolved; never reissue
    refresh. The actual adapter and claim store are NOT installed here.
    """
    proof.require()
    need(type(same_value_write_attempts) is int and 1<=same_value_write_attempts<=3,"PAIR_WRITE_ATTEMPT_BOUND")
    need(stored_intent.state==IN_FLIGHT and stored_intent.next_generation==expected_generation,"INTENT_READBACK_REQUIRED")
    try:claimed=claim_once(expected_generation)
    except Exception:raise PairFailure("ATTEMPT_CLAIM_UNCONFIRMED_NO_REFRESH") from None
    need(claimed is True,"ATTEMPT_ALREADY_CLAIMED_NO_REFRESH")
    try:
        # Adapter must return both complete token strings only on a verified
        # official success response; a timeout/rejection is never retried.
        access,refresh=refresh_once(stored_intent.refresh)
        result=Pair(expected_generation,READY,access,refresh)
        need(result.refresh!=stored_intent.refresh,"REFRESH_PAIR_NOT_ROTATED")
    except Exception:raise PairFailure("PROVIDER_OUTCOME_UNRESOLVED_NO_RETRY") from None
    # The complete encoded pair remains in this protected process across
    # bounded idempotent same-value storage attempts. Never call the provider
    # again. A crash before any acknowledged write is still an unresolved
    # distributed transaction; no local/file/artifact fallback is allowed.
    encoded=result.encode()
    for attempt in range(1,same_value_write_attempts+1):
        try:
            write_pair(encoded)
        except Exception:
            if attempt==same_value_write_attempts:
                raise PairFailure("PAIR_WRITE_UNCONFIRMED_NO_PROVIDER_RETRY") from None
        else:
            return dict(Generation=expected_generation,WriteAcknowledged=True,
                SameValueWriteAttempts=attempt,IndependentReadbackRequired=True,AccountAuthorizationRequired=True)

def readback_ready(raw,expected_generation):
    """Only a separately injected protected secret can supply raw here."""
    p=Pair.decode(raw).require_ready()
    need(p.generation==expected_generation,"PAIR_GENERATION_READBACK_MISMATCH")
    return p
