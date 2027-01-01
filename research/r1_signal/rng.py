"""Pure-stdlib PCG64 + SeedSequence, bit-identical to numpy.random.PCG64(SeedSequence(seed, spawn_key=...)).

Spec 4.1 asks for numpy.random.Generator(PCG64(seed)) with SeedSequence(seed, spawn_key=(config_index,)). numpy is not a
dependency of research/requirements.txt (spec 4.1: "fara dependente noi"), so the generator is implemented here and
pinned by frozen reference vectors computed with numpy 2.5.5 (research/test_r1_signal_aggregates.py). Bounded integers use
Lemire's multiply-shift rejection on the raw uint64 stream (declared; numpy's Generator.integers buffers 32-bit halves).
"""
from __future__ import annotations

_M32 = 0xFFFFFFFF
_M64 = (1 << 64) - 1
_M128 = (1 << 128) - 1
_INIT_A, _MULT_A, _INIT_B, _MULT_B = 0x43B0D7E5, 0x931E8875, 0x8B51F9DD, 0x58F38DED
_MIX_L, _MIX_R = 0xCA01F9DD, 0x4973F715
_POOL = 4
_PCG_MULT = (2549297995355413924 << 64) + 4865540595714422341


def _words32(v: int) -> list:
    if v < 0:
        raise ValueError("negative entropy")
    if v == 0:
        return [0]
    out = []
    while v:
        out.append(v & _M32)
        v >>= 32
    return out


class SeedSequence:
    def __init__(self, entropy: int, spawn_key: tuple = ()):
        self.entropy = int(entropy)
        self.spawn_key = tuple(int(x) for x in spawn_key)
        run = _words32(self.entropy)
        spawn = [w for k in self.spawn_key for w in _words32(k)]
        if spawn and len(run) < _POOL:
            run = run + [0] * (_POOL - len(run))
        ent = run + spawn
        hc = [_INIT_A]

        def hashmix(value):
            value = (value ^ hc[0]) & _M32
            hc[0] = (hc[0] * _MULT_A) & _M32
            value = (value * hc[0]) & _M32
            return value ^ (value >> 16)

        def mix(x, y):
            r = (_MIX_L * x - _MIX_R * y) & _M32
            return r ^ (r >> 16)
        pool = [hashmix(ent[i] if i < len(ent) else 0) for i in range(_POOL)]
        for s in range(_POOL):
            for d in range(_POOL):
                if s != d:
                    pool[d] = mix(pool[d], hashmix(pool[s]))
        for s in range(_POOL, len(ent)):
            for d in range(_POOL):
                pool[d] = mix(pool[d], hashmix(ent[s]))
        self.pool = pool

    def generate_state_u32(self, n: int) -> list:
        hc = _INIT_B
        out = []
        for i in range(n):
            v = self.pool[i % _POOL]
            v = (v ^ hc) & _M32
            hc = (hc * _MULT_B) & _M32
            v = (v * hc) & _M32
            out.append(v ^ (v >> 16))
        return out

    def generate_state_u64(self, n: int) -> list:
        w = self.generate_state_u32(2 * n)
        return [w[2 * i] | (w[2 * i + 1] << 32) for i in range(n)]


class PCG64:
    def __init__(self, seed_seq: SeedSequence):
        s0, s1, i0, i1 = seed_seq.generate_state_u64(4)
        initstate = (s0 << 64) | s1
        initseq = (i0 << 64) | i1
        self.inc = ((initseq << 1) | 1) & _M128
        self.state = 0
        self._step()
        self.state = (self.state + initstate) & _M128
        self._step()

    def _step(self):
        self.state = (self.state * _PCG_MULT + self.inc) & _M128

    def next_uint64(self) -> int:
        self._step()
        st = self.state
        x = ((st >> 64) ^ st) & _M64
        rot = st >> 122
        return ((x >> rot) | (x << ((64 - rot) & 63))) & _M64

    def integer(self, n: int) -> int:
        """Uniform integer in [0, n) (Lemire multiply-shift with rejection, unbiased)."""
        if n <= 0:
            raise ValueError("n must be positive")
        m = self.next_uint64() * n
        low = m & _M64
        if low < n:
            t = ((1 << 64) - n) % n
            while low < t:
                m = self.next_uint64() * n
                low = m & _M64
        return m >> 64

    def shuffle(self, seq: list) -> None:
        for i in range(len(seq) - 1, 0, -1):
            j = self.integer(i + 1)
            seq[i], seq[j] = seq[j], seq[i]


def generator(seed: int, config_index: int) -> PCG64:
    """Per-configuration stream (spec 4.1): SeedSequence(seed, spawn_key=(config_index,))."""
    return PCG64(SeedSequence(seed, spawn_key=(config_index,)))
