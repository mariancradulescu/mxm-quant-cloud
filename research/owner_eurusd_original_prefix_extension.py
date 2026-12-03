"""Recover the preceding authentic quote and reuse the proven empty interval.
No quote, calendar, price freshness or monetary recovery is invented.
"""
import argparse,copy,hashlib,json
from pathlib import Path
from . import owner_eurusd_original_conversion_source as base
from .bounded_exact_json import write

STUDY='OWNER_EURUSD_ORIGINAL_PREFIX_EXTENSION_1'
PRIOR=Path('docs/framework-evolution-20261203/eurusd-original-source-47090653662/source-result.json')
PRIOR_SHA='fd2c56add924b84f31ea6d1ee1798ed6a455d2e5890b35f2014cc4a908136fa2'
ORIGINAL_LOOKUP=base.clock_prefixes

def prior():
    if base.sha(PRIOR)!=PRIOR_SHA:raise ValueError('ORIGINAL_AUTHENTIC_ABSENCE_SHA')
    result=json.loads(PRIOR.read_text());coverage=result['Coverage']
    if result['RunId']!='47090653662' or result['SourceCaptureReceipt']['FailureClass'] is not None or len(coverage)!=2 or {r['Side'] for r in coverage}!={'BID','ASK'} or not all(r['Symbol']=='EURUSD' and r['Complete'] and r['AuthenticAbsence'] and r['From']==base.CLOCKS[0]-300000 and r['Through']==base.CLOCKS[-1] for r in coverage):raise ValueError('EXACT_REUSABLE_ABSENCE_INTERVAL')
    return result

def targets():
    p=prior()
    if base.sha(base.DIAGNOSIS)!=base.DIAGNOSIS_SHA:raise ValueError('EXACT_ORIGINAL_EQUITY_DIAGNOSIS')
    return [dict(Symbol='EURUSD',Mode='CLOSED_PREFIX',Session='PRECEDING_PREFIX_WITH_AUTHENTIC_ABSENCE_REUSE',
        From=base.CLOCKS[0]-4*86400000,Through=p['Coverage'][0]['From']-1,Clocks=base.CLOCKS,Sides=['BID','ASK'],
        ReusedAbsenceSourceSha256=PRIOR_SHA)]

def joined_prefixes(rows,coverage,evidence):
    previous=prior();extended=copy.deepcopy(rows)
    composition=dict(NewAuthenticatedPacketPlainSha256=evidence,PriorSourceResultSha256=PRIOR_SHA,
        PriorAuthenticatedPacketPlainSha256=previous['SourceCaptureReceipt']['Sealed']['plainSha256'])
    digest=hashlib.sha256(json.dumps(composition,sort_keys=True,separators=(',',':')).encode()).hexdigest()
    for row in extended:
        witness=row['Witness'];span=next(r for r in previous['Coverage'] if r['Side']==row['Side'])
        if witness['Status']=='AUTHENTIC_LATEST_PREFIX':
            if witness['SearchThrough']+1!=span['From'] or witness['At']>witness['SearchThrough']:raise ValueError('PREFIX_ABSENCE_ADJACENCY_OR_FUTURE_PRICE')
            witness['SearchThrough']=span['Through']
    return ORIGINAL_LOOKUP(extended,coverage,digest)

def configure():
    base.STUDY=STUDY;base.PROTECTED=Path('eurusd-prefix-extension-protected');base.PUBLIC=Path('eurusd-prefix-extension-public')
    base.targets=targets;base.clock_prefixes=joined_prefixes

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','capture','verify']);a=p.parse_args();configure()
    if a.stage=='check':targets();print('NEW_PRECEDING_PREFIX_SCOPE_REUSES_PRIOR_ABSENCE')
    elif a.stage=='capture':base.capture()
    else:
        base.verify();registry_path=base.PUBLIC/'verified-valuation-registry.json';result_path=base.PUBLIC/'source-result.json'
        registry=json.loads(registry_path.read_text());result=json.loads(result_path.read_text())
        proof=dict(Method='AUTHENTIC_LATEST_PREFIX_PLUS_ADJACENT_AUTHENTIC_NO_QUOTES',PriorResultSha256=PRIOR_SHA,
            PriorPacketPlainSha256=prior()['SourceCaptureReceipt']['Sealed']['plainSha256'],
            NewPacketPlainSha256=result['SourceCaptureReceipt']['Sealed']['plainSha256'],
            FreshnessOrMarketClosureNotInferred=True)
        registry['PrefixComposition']=proof;write(registry_path,registry)
        result['PrefixComposition']=proof;result['RegistrySha256']=base.sha(registry_path);write(result_path,result)
