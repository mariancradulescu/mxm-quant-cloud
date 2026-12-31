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


# Permanent rule (COORDINATOR 2026-12-31): a failure of OUR job/code (exception, timeout, missing artifact download, decode
# error, upstream helper exit) never proves that data does not exist or was not provided. Such failures carry this explicit
# internal code/exit, never a 'missing / absent / not provided' label; a data verdict must cite evidence from the source.
INTERNAL_ERROR = "MXM_R1_INTERNAL_ERROR"
INTERNAL_EXIT = 20
INTERNAL_STATUS = "INTERNAL_ERROR"


def internal(detail: str = ""):
    raise R1Error(INTERNAL_ERROR, INTERNAL_EXIT, detail)
