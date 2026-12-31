"""R1 fail-closed error type: every failure carries an MXM_R1_* code and the spec 7.3 exit code."""
from __future__ import annotations


class R1Error(SystemExit):
    def __init__(self, code: str, exit_code: int, detail: str = ""):
        self.r1_code = code
        self.exit_code = exit_code
        msg = code + ((":" + detail[:120]) if detail else "")
        super().__init__(msg)
        self.message = msg


def fail(code: str, exit_code: int, detail: str = ""):
    raise R1Error(code, exit_code, detail)
