"""Synthetic positive controls only. Never starts cTrader or receives credentials."""
import json
import os
from pathlib import Path
import shutil
import socket
import sys

ROOT = Path("/mxm-boundary")
MARKER = "MXM_RUNTIME_SYNTHETIC_20261204"
FD = 100

def check(name, condition):
    if not condition:
        raise RuntimeError(name)
    return name

def main():
    if sys.argv[1:] != [MARKER]:
        raise RuntimeError("EXACT_SYNTHETIC_ARGUMENT_REQUIRED")
    if os.environ.get("MXM_PARENT_SYNTHETIC_SECRET") != MARKER:
        raise RuntimeError("SYNTHETIC_ENV_REQUIRED")
    permitted = {"PATH", "LC_CTYPE", "MXM_PARENT_SYNTHETIC_SECRET"}
    if set(os.environ) - permitted:
        raise RuntimeError("NON_SYNTHETIC_ENVIRONMENT_REFUSED")
    ROOT.mkdir(mode=0o755)  # refuses to overwrite an existing fixture
    results = []
    opened_fd = False
    try:
        private = ROOT / "private"
        control = ROOT / "control"
        private.mkdir(mode=0o700)
        control.mkdir(mode=0o755)
        for name in ("ctid.pwd", "session.bin"):
            path = private / name
            path.write_text(MARKER)
            path.chmod(0o600)
            results.append(check("PARENT_" + name, path.read_text() == MARKER))
        # Never overwrite an existing inherited descriptor.
        if (Path("/proc/self/fd") / str(FD)).exists():
            raise RuntimeError("DESCRIPTOR_ALREADY_OCCUPIED")
        with (private / "ctid.pwd").open("rb") as f:
            os.dup2(f.fileno(), FD, inheritable=True)
            opened_fd = True
            results.append(check("PARENT_FD_100", os.pread(FD, len(MARKER), 0).decode() == MARKER))
        results.append(check("PARENT_ENV_PROC", ("MXM_PARENT_SYNTHETIC_SECRET=" + MARKER).encode() in Path("/proc/self/environ").read_bytes().split(b"\0")))
        results.append(check("PARENT_ARG_PROC", MARKER.encode() in Path("/proc/self/cmdline").read_bytes().split(b"\0")))
        with open("/proc/self/mem", "rb"):
            results.append("PARENT_MEMORY_DESCRIPTOR_OPEN")
        with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as unix, socket.socket(socket.AF_INET, socket.SOCK_STREAM) as tcp:
            unix.bind(str(private / "canary.sock"))
            tcp.bind(("127.0.0.1", 0))
            unix.listen(1)
            tcp.listen(1)
            port = tcp.getsockname()[1]
            for filename, value in (("nonce.txt", MARKER), ("parent-pid.txt", str(os.getpid())), ("loopback-port.txt", str(port))):
                path = control / filename
                path.write_text(value)
                path.chmod(0o644)
                results.append(check("CONTROL_" + filename, path.read_text() == value))
            for family, address, listener, name in ((socket.AF_UNIX, str(private / "canary.sock"), unix, "PARENT_UNIX_LISTENER"), (socket.AF_INET, ("127.0.0.1", port), tcp, "PARENT_LOOPBACK_LISTENER")):
                listener.settimeout(2)
                with socket.socket(family, socket.SOCK_STREAM) as client:
                    client.settimeout(2)
                    client.connect(address)
                    accepted, _ = listener.accept()
                    with accepted:
                        client.sendall(MARKER.encode())
                        received = bytearray()
                        while len(received) < len(MARKER):
                            block = accepted.recv(len(MARKER) - len(received))
                            if not block:
                                break
                            received.extend(block)
                        results.append(check(name, bytes(received) == MARKER.encode()))
        results.append(check("PARENT_PROCESS_VISIBLE", Path("/proc", str(os.getpid())).is_dir()))
    finally:
        if opened_fd:
            os.close(FD)
        shutil.rmtree(ROOT)
    results.append(check("FIXTURE_ROOT_REMOVED", not ROOT.exists()))
    print(json.dumps({"Schema": "MXM_SYNTHETIC_PARENT_FIXTURE_V1", "PositiveControls": results,
        "FixtureOnly": True, "ActualAlgorithmWorkerExecuted": False, "CredentialIsolationCertified": False,
        "RealCredentialsUsed": False, "NativeBacktestPasses": 0, "Orders": 0, "CloudActivated": False}))

if __name__ == "__main__":
    main()
