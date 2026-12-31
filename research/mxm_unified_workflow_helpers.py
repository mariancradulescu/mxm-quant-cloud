#!/usr/bin/env python3
"""Deterministic helpers for the 3 unified MXM operational workflows (MC-29 R2).

Provides:
  1. verify-custody-archive: fail-closed SHA-256 + strict exact-file-set + symlink-free +
     strict chunk-manifest.json verification.
  2. audit-runtime-isolation-probe: single-pass C# lexical audit across all *.cs probe sources
     (AccessRights.None, zero LocalStorage, zero sync/Async trading APIs), structural PE/ZIP
     validation of compiled .dll/.algo artifacts, and positive-controls fixture compilation check.
  3. run-resumable-collection: resumable multi-chunk broker collection with mandatory root and
     per-chunk SHA-256 + exact-file-set + symlink-free verification, deterministic try/finally
     partial manifest & SHA256SUMS emission on failure, and explicit D4 gap-audit summary receipt.

Zero secrets are printed; zero orders or external activations occur.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import py_compile
import re
import shutil
import signal
import subprocess
import sys
import zipfile
from pathlib import Path
from typing import Callable


TRADING_API_PATTERN = re.compile(
    r"\b(?:"
    r"ExecuteMarketOrder|ExecuteMarketOrderAsync|"
    r"ExecuteMarketRangeOrder|ExecuteMarketRangeOrderAsync|"
    r"PlaceLimitOrder|PlaceLimitOrderAsync|"
    r"PlaceStopOrder|PlaceStopOrderAsync|"
    r"PlaceStopLimitOrder|PlaceStopLimitOrderAsync|"
    r"ClosePosition|ClosePositionAsync|"
    r"ModifyPosition|ModifyPositionAsync|"
    r"CancelPendingOrder|CancelPendingOrderAsync|"
    r"ModifyPendingOrder|ModifyPendingOrderAsync|"
    r"ReversePosition|ReversePositionAsync"
    r")\b"
)


def safe_rel(rel: str) -> str:
    norm = rel.replace("\\", "/").strip()
    if norm.startswith("./"):
        norm = norm[2:]
    if not norm or norm.startswith("/") or ".." in norm.split("/"):
        raise SystemExit(f"MXM_UNIFIED_UNSAFE_RELATIVE_PATH:{rel}")
    return norm


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def _assert_no_symlinks_and_list_files(directory: Path) -> set[str]:
    """Walk directory without following symlinks; reject any symlink and return all regular files (excluding SHA256SUMS)."""
    if directory.is_symlink():
        raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{directory}")
    if not directory.is_dir():
        raise SystemExit(f"MXM_CUSTODY_DIR_MISSING:{directory}")
    root_resolved = directory.resolve()
    actual_files: set[str] = set()
    for dirpath, dirnames, filenames in os.walk(directory, followlinks=False):
        dp = Path(dirpath)
        if dp.is_symlink():
            raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{dp}")
        for d in dirnames:
            cand = dp / d
            if cand.is_symlink():
                raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{cand}")
        for fname in filenames:
            cand = dp / fname
            if cand.is_symlink():
                raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{cand}")
            resolved = cand.resolve()
            if not resolved.is_relative_to(root_resolved):
                raise SystemExit(f"MXM_CUSTODY_PATH_ESCAPE_FORBIDDEN:{cand}")
            rel = cand.relative_to(directory).as_posix()
            if rel != "SHA256SUMS":
                actual_files.add(rel)
    return actual_files


def parse_sha256sums(sums_path: Path) -> dict[str, str]:
    if sums_path.is_symlink():
        raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{sums_path}")
    if not sums_path.is_file():
        raise SystemExit(f"MXM_CUSTODY_SHA256SUMS_MISSING:{sums_path}")
    sums: dict[str, str] = {}
    for raw_line in sums_path.read_text(encoding="utf-8").splitlines():
        line = raw_line.strip()
        if not line:
            continue
        parts = line.split(None, 1)
        if len(parts) != 2 or not re.fullmatch(r"[0-9a-fA-F]{64}", parts[0]):
            raise SystemExit(f"MXM_CUSTODY_SHA256SUMS_MALFORMED:{sums_path}")
        rel = safe_rel(parts[1].strip())
        if rel in sums:
            raise SystemExit(f"MXM_CUSTODY_SHA256SUMS_DUPLICATE:{rel}")
        sums[rel] = parts[0].lower()
    if not sums:
        raise SystemExit(f"MXM_CUSTODY_SHA256SUMS_EMPTY:{sums_path}")
    return sums


def verify_directory_sha256sums(directory: Path) -> dict[str, str]:
    actual_files = _assert_no_symlinks_and_list_files(directory)
    sums = parse_sha256sums(directory / "SHA256SUMS")
    root_resolved = directory.resolve()
    for rel, expected in sums.items():
        target_raw = directory / rel
        if target_raw.is_symlink():
            raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{rel}")
        target = target_raw.resolve()
        if not target.is_relative_to(root_resolved) or not target.is_file():
            raise SystemExit(f"MXM_CUSTODY_FILE_MISSING:{rel}")
        actual = sha256_file(target)
        if actual != expected:
            raise SystemExit(f"MXM_CUSTODY_SHA256_MISMATCH:{rel}")
    extras = sorted(actual_files - set(sums.keys()))
    if extras:
        raise SystemExit(f"MXM_CUSTODY_UNHASHED_FILES_PRESENT:{','.join(extras[:10])}")
    return sums


def write_directory_sha256sums(directory: Path, atomic: bool = False) -> dict[str, str]:
    root = directory.resolve()
    entries: list[tuple[str, str]] = []
    for p in sorted(root.rglob("*")):
        if p.is_symlink():
            raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{p}")
        if not p.is_file():
            continue
        rel = p.relative_to(root).as_posix()
        if rel == "SHA256SUMS":
            continue
        entries.append((rel, sha256_file(p)))
    lines = [f"{digest}  ./{rel}" for rel, digest in entries]
    body = "\n".join(lines) + ("\n" if lines else "")
    if atomic:
        _atomic_write_text(root / "SHA256SUMS", body)
    else:
        (root / "SHA256SUMS").write_text(body, encoding="utf-8")
    return {rel: digest for rel, digest in entries}


def _validate_chunk_dir(base_dir: Path, dname: str) -> Path:
    safe_dname = safe_rel(dname)
    if "/" in safe_dname or not re.fullmatch(r"chunk-[0-9]{3,}", safe_dname):
        raise SystemExit(f"MXM_CUSTODY_MANIFEST_CHUNK_DIR_INVALID:{dname}")
    cdir = base_dir / safe_dname
    if cdir.is_symlink():
        raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{safe_dname}")
    if not cdir.is_dir():
        raise SystemExit(f"MXM_CUSTODY_CHUNK_DIR_MISSING:{safe_dname}")
    base_resolved = base_dir.resolve()
    if not cdir.resolve().is_relative_to(base_resolved):
        raise SystemExit(f"MXM_CUSTODY_PATH_ESCAPE_FORBIDDEN:{safe_dname}")
    return cdir


def verify_custody_archive(archive_dir: Path, manifest_path: Path | None = None) -> dict:
    if archive_dir.is_symlink():
        raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{archive_dir}")
    if not archive_dir.is_dir():
        raise SystemExit(f"MXM_CUSTODY_ARCHIVE_DIR_MISSING:{archive_dir}")
    root_sums = verify_directory_sha256sums(archive_dir)

    mpath = manifest_path if manifest_path is not None else (archive_dir / "chunk-manifest.json")
    manifest_verified = False
    verified_chunks = 0
    if mpath.is_symlink():
        raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{mpath}")
    if mpath.is_file():
        data = json.loads(mpath.read_text(encoding="utf-8"))
        if not isinstance(data, dict):
            raise SystemExit("MXM_CUSTODY_MANIFEST_INVALID_JSON_OBJECT")
        chunks = data.get("chunks")
        if not isinstance(chunks, list):
            raise SystemExit("MXM_CUSTODY_MANIFEST_CHUNKS_INVALID")
        seen_dirs: set[str] = set()
        seen_indices: set[int] = set()
        for entry in chunks:
            if not isinstance(entry, dict) or not isinstance(entry.get("dir"), str):
                raise SystemExit("MXM_CUSTODY_MANIFEST_CHUNK_INVALID")
            dname = entry["dir"]
            if dname in seen_dirs:
                raise SystemExit(f"MXM_CUSTODY_MANIFEST_DUPLICATE_CHUNK:{dname}")
            seen_dirs.add(dname)
            if "chunkIndex" in entry:
                cidx = entry["chunkIndex"]
                if type(cidx) is not int or cidx < 0 or cidx in seen_indices:
                    raise SystemExit(f"MXM_CUSTODY_MANIFEST_DUPLICATE_CHUNK:{cidx}")
                seen_indices.add(cidx)
            cdir = _validate_chunk_dir(archive_dir, dname)
            verify_directory_sha256sums(cdir)
            verified_chunks += 1
        manifest_verified = True
    elif manifest_path is not None:
        raise SystemExit(f"MXM_CUSTODY_MANIFEST_MISSING:{manifest_path}")

    return {
        "status": "VERIFIED",
        "archiveDir": str(archive_dir),
        "verifiedRootFilesCount": len(root_sums),
        "manifestVerified": manifest_verified,
        "verifiedChunksCount": verified_chunks,
    }


def strip_csharp_comments_and_literals(src: str) -> str:
    """Single-pass C# lexical stripper preserving line numbers and interpolated {expr} code."""
    out: list[str] = []
    i = 0
    n = len(src)
    interp_braces: list[list] = []  # stack of [verbatim_bool, brace_depth]
    while i < n:
        ch = src[i]
        nxt = src[i + 1] if i + 1 < n else ""
        # Line comment
        if ch == "/" and nxt == "/":
            while i < n and src[i] != "\n":
                i += 1
            continue
        # Block comment
        if ch == "/" and nxt == "*":
            i += 2
            while i < n - 1 and not (src[i] == "*" and src[i + 1] == "/"):
                if src[i] == "\n":
                    out.append("\n")
                i += 1
            i += 2
            continue
        # Raw string literal ("""...""")
        if ch == '"' and src[i : i + 3] == '"""':
            q = 0
            while i + q < n and src[i + q] == '"':
                q += 1
            i += q
            out.append(" ")
            while i < n:
                if src[i] == '"':
                    cq = 0
                    while i + cq < n and src[i + cq] == '"':
                        cq += 1
                    if cq >= q:
                        i += cq
                        break
                    i += cq
                    continue
                if src[i] == "\n":
                    out.append("\n")
                i += 1
            continue
        # Interpolated string ($"...", $@"...", @$"...")
        is_interp = False
        is_verb = False
        if ch == "$" and nxt == '"':
            is_interp, is_verb, i = True, False, i + 2
        elif ((ch == "$" and nxt == "@") or (ch == "@" and nxt == "$")) and i + 2 < n and src[i + 2] == '"':
            is_interp, is_verb, i = True, True, i + 3
        if is_interp:
            out.append(" ")
            while i < n:
                c = src[i]
                if is_verb:
                    if c == '"' and i + 1 < n and src[i + 1] == '"':
                        i += 2
                        continue
                    if c == '"':
                        i += 1
                        break
                else:
                    if c == "\\":
                        i += 2
                        continue
                    if c == '"':
                        i += 1
                        break
                if c == "{" and i + 1 < n and src[i + 1] == "{":
                    i += 2
                    continue
                if c == "}" and i + 1 < n and src[i + 1] == "}":
                    i += 2
                    continue
                if c == "{":
                    interp_braces.append([is_verb, 1])
                    out.append("{")
                    i += 1
                    break
                if c == "\n":
                    out.append("\n")
                i += 1
            continue
        # Verbatim string (@"...")
        if ch == "@" and nxt == '"':
            i += 2
            out.append(" ")
            while i < n:
                if src[i] == '"' and i + 1 < n and src[i + 1] == '"':
                    i += 2
                    continue
                if src[i] == '"':
                    i += 1
                    break
                if src[i] == "\n":
                    out.append("\n")
                i += 1
            continue
        # Regular string ("...")
        if ch == '"':
            i += 1
            out.append(" ")
            while i < n:
                if src[i] == "\\":
                    i += 2
                    continue
                if src[i] == '"':
                    i += 1
                    break
                if src[i] == "\n":
                    out.append("\n")
                i += 1
            continue
        # Char literal ('...')
        if ch == "'":
            i += 1
            out.append(" ")
            while i < n:
                if src[i] == "\\":
                    i += 2
                    continue
                if src[i] == "'":
                    i += 1
                    break
                if src[i] == "\n":
                    out.append("\n")
                i += 1
            continue
        # Track nested braces inside interpolated expressions
        if interp_braces:
            if ch == "{":
                interp_braces[-1][1] += 1
            elif ch == "}":
                interp_braces[-1][1] -= 1
                if interp_braces[-1][1] == 0:
                    verb_flag, _ = interp_braces.pop()
                    out.append("}")
                    i += 1
                    # Resume interpolated string literal after closing '}'
                    while i < n:
                        c = src[i]
                        if verb_flag:
                            if c == '"' and i + 1 < n and src[i + 1] == '"':
                                i += 2
                                continue
                            if c == '"':
                                i += 1
                                break
                        else:
                            if c == "\\":
                                i += 2
                                continue
                            if c == '"':
                                i += 1
                                break
                        if c == "{" and i + 1 < n and src[i + 1] == "{":
                            i += 2
                            continue
                        if c == "}" and i + 1 < n and src[i + 1] == "}":
                            i += 2
                            continue
                        if c == "{":
                            interp_braces.append([verb_flag, 1])
                            out.append("{")
                            i += 1
                            break
                        if c == "\n":
                            out.append("\n")
                        i += 1
                    continue
        out.append(ch)
        i += 1
    return "".join(out)


def audit_runtime_isolation_probe(repo_root: Path) -> dict:
    probe_dir = repo_root / "research" / "RuntimeIsolationProbe"
    probe_cs = probe_dir / "MxmRuntimeIsolationProbe.cs"
    fixture_py = probe_dir / "fixture_positive_controls.py"
    dll_path = probe_dir / "bin" / "Release" / "net10.0" / "RuntimeIsolationProbe.dll"
    algo_path = probe_dir / "bin" / "Release" / "net10.0" / "research.algo"

    if not probe_cs.is_file() or probe_cs.is_symlink():
        raise SystemExit("MXM_RUNTIME_PROBE_SOURCE_MISSING")
    if not fixture_py.is_file() or fixture_py.is_symlink():
        raise SystemExit("MXM_RUNTIME_PROBE_FIXTURE_MISSING")
    if dll_path.is_symlink() or not dll_path.is_file() or dll_path.stat().st_size == 0:
        raise SystemExit("MXM_RUNTIME_PROBE_DLL_MISSING_OR_EMPTY")
    if algo_path.is_symlink() or not algo_path.is_file() or algo_path.stat().st_size == 0:
        raise SystemExit("MXM_RUNTIME_PROBE_ALGO_MISSING_OR_EMPTY")

    # Structural binary validation: PE/MZ header for .dll, valid non-empty ZIP archive for .algo
    dll_size = dll_path.stat().st_size
    with dll_path.open("rb") as f:
        dll_magic = f.read(2)
    if dll_size <= 512 or dll_magic != b"MZ":
        raise SystemExit("MXM_RUNTIME_PROBE_DLL_INVALID_PE")

    algo_bytes = algo_path.read_bytes()
    is_algo_v2 = len(algo_bytes) > 64 and algo_bytes.startswith(b"algo") and (b"\x1f\x8b" in algo_bytes[:32])
    is_algo_zip = False
    if not is_algo_v2 and zipfile.is_zipfile(algo_path):
        with zipfile.ZipFile(algo_path, "r") as zf:
            is_algo_zip = bool(zf.namelist()) and (zf.testzip() is None)
    if not (is_algo_v2 or is_algo_zip):
        raise SystemExit("MXM_RUNTIME_PROBE_ALGO_INVALID_FORMAT")

    # Scan ALL *.cs source files under probe_dir (excluding bin/ and obj/)
    cs_files: list[Path] = []
    for dirpath, dirnames, filenames in os.walk(probe_dir, followlinks=False):
        dirnames[:] = sorted(d for d in dirnames if d not in ("bin", "obj"))
        dp = Path(dirpath)
        if dp.is_symlink():
            raise SystemExit(f"MXM_RUNTIME_PROBE_SYMLINK_FORBIDDEN:{dp}")
        for fname in sorted(filenames):
            if not fname.endswith(".cs"):
                continue
            cand = dp / fname
            if cand.is_symlink():
                raise SystemExit(f"MXM_RUNTIME_PROBE_SYMLINK_FORBIDDEN:{cand}")
            cs_files.append(cand)

    access_rights_none = False
    is_robot_library = False
    local_storage_hits = 0
    trading_api_hits = 0
    for cs_path in cs_files:
        code_only = strip_csharp_comments_and_literals(cs_path.read_text(encoding="utf-8"))
        if re.search(r"AccessRights\s*=\s*AccessRights\.None", code_only):
            access_rights_none = True
        if re.search(r"class\s+MxmRuntimeIsolationProbe\s*:\s*Robot\b", code_only):
            is_robot_library = True
        local_storage_hits += len(re.findall(r"\bLocalStorage\b", code_only))
        trading_api_hits += len(TRADING_API_PATTERN.findall(code_only))

    if not access_rights_none:
        raise SystemExit("MXM_RUNTIME_PROBE_ACCESS_RIGHTS_NONE_MISSING")
    if local_storage_hits != 0:
        raise SystemExit("MXM_RUNTIME_PROBE_LOCAL_STORAGE_FORBIDDEN")
    if trading_api_hits != 0:
        raise SystemExit("MXM_RUNTIME_PROBE_TRADING_API_FORBIDDEN")
    if not is_robot_library:
        raise SystemExit("MXM_RUNTIME_PROBE_ROBOT_CLASS_MISSING")

    py_compile.compile(str(fixture_py), doraise=True)

    return {
        "schema": "MXM_RUNTIME_ISOLATION_PROBE_AUDIT_V1",
        "status": "VERIFIED_COMPILED_LIBRARY",
        "probeCompiled": True,
        "isCTraderRobotAlgoLibrary": True,
        "requiresCTraderHostToExecute": True,
        "executedInCTraderHost": False,
        "accessRightsNoneVerified": True,
        "executableLocalStorageCount": 0,
        "tradingApiCallsCount": 0,
        "csFilesScanned": len(cs_files),
        "fixturePositiveControlsCompileVerified": True,
        "dllPeHeaderVerified": True,
        "algoFormatVerified": True,
        "dllSha256": sha256_file(dll_path),
        "dllBytes": dll_size,
        "algoSha256": sha256_file(algo_path),
        "algoBytes": algo_path.stat().st_size,
    }


def _same_symbol_set(a: object, b: object) -> bool:
    return (
        isinstance(a, list)
        and isinstance(b, list)
        and len(a) == len(b)
        and set(a) == set(b)
    )


def _recover_verified_chunks_without_root_manifest(resume_dir: Path, plan: dict) -> dict[int, Path]:
    """Validated per-chunk resume for prior runs cancelled before writing root SHA256SUMS/chunk-manifest.json.

    Every candidate chunk-NNN directory is still verified strictly against its own
    chunk-NNN/SHA256SUMS and chunk-NNN/manifest.json (complete=True, matching mode/symbols/bounds).
    """
    planned_by_idx = {c["chunkIndex"]: c for c in plan["chunks"]}
    verified: dict[int, Path] = {}
    for entry in sorted(resume_dir.iterdir()):
        if entry.is_symlink():
            raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{entry}")
        if not entry.is_dir() or not re.fullmatch(r"chunk-[0-9]{3}", entry.name):
            continue
        idx = int(entry.name.split("-", 1)[1])
        if idx not in planned_by_idx:
            continue
        if not (entry / "SHA256SUMS").is_file() or not (entry / "manifest.json").is_file():
            continue
        cdir = _validate_chunk_dir(resume_dir, entry.name)
        verify_directory_sha256sums(cdir)
        man = json.loads((cdir / "manifest.json").read_text(encoding="utf-8"))
        st = man.get("status") if isinstance(man, dict) else None
        cpl = st.get("plan") if isinstance(st, dict) else None
        if not isinstance(st, dict) or st.get("complete") is not True or not isinstance(cpl, dict):
            continue
        pchunk = planned_by_idx[idx]
        if cpl.get("mode") != plan["mode"] or not _same_symbol_set(cpl.get("symbols"), plan["symbols"]):
            raise SystemExit("MXM_COLLECTION_RESUME_PLAN_MISMATCH")
        if cpl.get("startMs") != pchunk["startMs"] or cpl.get("endMs") != pchunk["endMs"]:
            raise SystemExit(f"MXM_COLLECTION_RESUME_CHUNK_BOUNDS_MISMATCH:{idx}")
        verified[idx] = cdir
    return verified


def _load_resumable_chunks(resume_dir: Path, plan: dict) -> dict[int, Path]:
    if resume_dir.is_symlink():
        raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{resume_dir}")
    if not resume_dir.is_dir():
        raise SystemExit(f"MXM_COLLECTION_RESUME_DIR_MISSING:{resume_dir}")
    root_sums = resume_dir / "SHA256SUMS"
    manifest_path = resume_dir / "chunk-manifest.json"
    if manifest_path.is_symlink():
        raise SystemExit(f"MXM_CUSTODY_SYMLINK_FORBIDDEN:{manifest_path}")

    # Validated per-chunk fallback ONLY when prior run was terminated before writing root
    # SHA256SUMS and chunk-manifest.json. Whenever root SHA256SUMS OR chunk-manifest.json
    # exists, root SHA256SUMS verification remains mandatory and fail-closed.
    if not root_sums.exists() and not manifest_path.exists():
        recovered = _recover_verified_chunks_without_root_manifest(resume_dir, plan)
        if not recovered:
            raise SystemExit(f"MXM_CUSTODY_SHA256SUMS_MISSING:{root_sums}")
        return recovered

    verify_directory_sha256sums(resume_dir)
    if not manifest_path.is_file():
        raise SystemExit(f"MXM_COLLECTION_RESUME_MANIFEST_MISSING:{manifest_path}")
    prior = json.loads(manifest_path.read_text(encoding="utf-8"))
    if not isinstance(prior, dict):
        raise SystemExit("MXM_COLLECTION_RESUME_MANIFEST_INVALID")
    if prior.get("mode") != plan["mode"] or not _same_symbol_set(prior.get("symbols"), plan["symbols"]):
        raise SystemExit("MXM_COLLECTION_RESUME_PLAN_MISMATCH")
    prior_chunks = prior.get("chunks")
    if not isinstance(prior_chunks, list):
        raise SystemExit("MXM_COLLECTION_RESUME_CHUNKS_INVALID")

    planned_by_idx = {c["chunkIndex"]: c for c in plan["chunks"]}
    verified: dict[int, Path] = {}
    seen_dirs: set[str] = set()
    for entry in prior_chunks:
        if not isinstance(entry, dict) or not isinstance(entry.get("dir"), str):
            raise SystemExit("MXM_COLLECTION_RESUME_CHUNK_ENTRY_INVALID")
        idx = entry.get("chunkIndex")
        if type(idx) is not int or idx in verified:
            raise SystemExit(f"MXM_COLLECTION_RESUME_DUPLICATE_OR_INVALID_INDEX:{idx}")
        if idx not in planned_by_idx:
            continue
        pchunk = planned_by_idx[idx]
        if entry.get("startUtc") != pchunk["startUtc"] or entry.get("endUtc") != pchunk["endUtc"]:
            raise SystemExit(f"MXM_COLLECTION_RESUME_CHUNK_BOUNDS_MISMATCH:{idx}")
        dname = entry["dir"]
        if dname in seen_dirs:
            raise SystemExit(f"MXM_COLLECTION_RESUME_DUPLICATE_DIR:{dname}")
        seen_dirs.add(dname)
        cdir = _validate_chunk_dir(resume_dir, dname)
        verify_directory_sha256sums(cdir)
        # R1-M1: only chunks whose own sealed manifest.json reports status.complete is True
        # are resumable; partialSymbolFailure chunks are re-collected, never skipped.
        if _read_chunk_status(cdir).get("complete") is not True:
            continue
        verified[idx] = cdir
    return verified


def _read_chunk_status(cdir: Path) -> dict:
    """Return chunk manifest.json["status"] (fail-closed: {} when missing/invalid)."""
    mpath = cdir / "manifest.json"
    if not mpath.is_file():
        return {}
    try:
        man = json.loads(mpath.read_text(encoding="utf-8"))
    except (ValueError, OSError):
        return {}
    st = man.get("status") if isinstance(man, dict) else None
    return st if isinstance(st, dict) else {}


def _chunk_terms_complete(cdir: Path) -> bool:
    cs = _read_chunk_status(cdir).get("contractSpecs")
    return isinstance(cs, dict) and cs.get("termsComplete") is True


def _atomic_write_text(path: Path, text: str) -> None:
    """R1-m2: temp file in the same directory + fsync + os.replace (atomic on POSIX)."""
    tmp = path.with_name(f".{path.name}.tmp-{os.getpid()}")
    try:
        with open(tmp, "w", encoding="utf-8") as fh:
            fh.write(text)
            fh.flush()
            os.fsync(fh.fileno())
        os.replace(tmp, path)
    finally:
        if tmp.exists():
            tmp.unlink()


def _write_collection_checkpoint(out_root: Path, manifest: dict, plan: dict) -> None:
    _atomic_write_text(out_root / "chunk-manifest.json", json.dumps(manifest, indent=2) + "\n")
    if plan["lane"] == "D4_gap_audit":
        d4_report = {
            "schema": "MXM_D4_GAP_AUDIT_SUMMARY_V1",
            "lane": "D4_gap_audit",
            "gapAuditDerivedFromH1M5": True,
            "derivedFromMode": "h1_m5_bid_ask",
            "symbols": plan["symbols"],
            "plannedChunks": manifest["plannedChunks"],
            "completedChunks": manifest["completedChunks"],
            "complete": manifest["complete"],
            "note": "D4 session/weekend close gaps are deterministically derived from collected D1 H1 BID/ASK bars inside each chunk.",
        }
        _atomic_write_text(out_root / "d4-gap-audit-summary.json", json.dumps(d4_report, indent=2) + "\n")
    write_directory_sha256sums(out_root, atomic=True)


def run_resumable_collection(
    plan: dict,
    recipient_dir: Path,
    out_root: Path,
    resume_dir: Path | None = None,
    chunk_runner: Callable[[dict, Path, Path], None] | None = None,
) -> dict:
    out_root.mkdir(parents=True, exist_ok=True)
    resumable = _load_resumable_chunks(resume_dir, plan) if resume_dir is not None else {}

    def default_runner(chunk_plan: dict, rec_dir: Path, cdir: Path) -> None:
        env = dict(os.environ)
        env["MXM_WAVE2_PLAN"] = json.dumps(chunk_plan, separators=(",", ":"))
        subprocess.run(
            [
                sys.executable,
                "-m",
                "research.mxm_wave2_readonly_collect",
                "--recipient",
                str(rec_dir),
                "--out",
                str(cdir),
            ],
            env=env,
            check=True,
        )

    runner = chunk_runner or default_runner
    manifest: dict = {
        "lane": plan["lane"],
        "mode": plan["mode"],
        "symbols": plan["symbols"],
        "tokenLane": plan["tokenLane"],
        "readOnly": True,
        "orderExecutionAllowed": False,
        "gapAuditDerivedFromH1M5": plan["lane"] == "D4_gap_audit",
        "resumedFromPriorArtifact": resume_dir is not None,
        "plannedChunks": len(plan["chunks"]),
        "completedChunks": 0,
        "complete": False,
        "failedChunkIndex": None,
        "failedSymbols": [],
        "incompleteChunks": [],
        "chunks": [],
    }

    prev_sigterm = None
    has_sigterm = hasattr(signal, "SIGTERM")

    def _on_sigterm(_signum, _frame):
        manifest["terminatedBySignal"] = "SIGTERM"
        raise SystemExit(143)

    if has_sigterm:
        try:
            prev_sigterm = signal.signal(signal.SIGTERM, _on_sigterm)
        except ValueError:
            prev_sigterm = None

    # R1-m1: only resumed chunks whose sealed manifest proves termsComplete is True count.
    contract_specs_captured = any(_chunk_terms_complete(p) for p in resumable.values())
    try:
        for chunk in plan["chunks"]:
            idx = chunk["chunkIndex"]
            chunk_dir = out_root / f"chunk-{idx:03d}"
            if idx in resumable:
                if chunk_dir.exists():
                    shutil.rmtree(chunk_dir)
                shutil.copytree(resumable[idx], chunk_dir, symlinks=False)
                manifest["chunks"].append({
                    "chunkIndex": idx,
                    "startUtc": chunk["startUtc"],
                    "endUtc": chunk["endUtc"],
                    "dir": chunk_dir.name,
                    "resumed": True,
                    "complete": True,
                })
                # VI.B-2: count only chunks proven complete (an earlier fresh chunk may be incomplete).
                manifest["completedChunks"] = sum(1 for c in manifest["chunks"] if c.get("complete") is True)
                _write_collection_checkpoint(out_root, manifest, plan)
                continue

            chunk_plan = {
                "mode": plan["mode"],
                "symbols": plan["symbols"],
                "startMs": chunk["startMs"],
                "endMs": chunk["endMs"],
                "readOnly": True,
                "lane": plan["lane"],
                "skipContractSpecs": bool(contract_specs_captured
                                          and plan["mode"] not in ("contract_specs", "public_contract_terms")),
            }
            try:
                runner(chunk_plan, recipient_dir, chunk_dir)
            except BaseException:
                manifest["failedChunkIndex"] = idx
                raise
            # VI.B-1: contract specs count as captured ONLY when this chunk's sealed status proves termsComplete;
            # otherwise later chunks must keep collecting them (fail-closed, no silent incomplete specs).
            contract_specs_captured = contract_specs_captured or _chunk_terms_complete(chunk_dir)
            cstatus = _read_chunk_status(chunk_dir)
            chunk_complete = cstatus.get("complete") is True
            entry = {
                "chunkIndex": idx,
                "startUtc": chunk["startUtc"],
                "endUtc": chunk["endUtc"],
                "dir": chunk_dir.name,
                "resumed": False,
                "complete": chunk_complete,
            }
            if not chunk_complete:
                # R1-M1: chunk stays sealed (its own SHA256SUMS), but is NOT counted complete.
                fsyms = cstatus.get("failedSymbols")
                fsyms = [s for s in fsyms if isinstance(s, str)] if isinstance(fsyms, list) else []
                entry["failedSymbols"] = fsyms
                entry["partialSymbolFailure"] = cstatus.get("partialSymbolFailure") is True
                manifest["incompleteChunks"].append(idx)
                for s in fsyms:
                    if s not in manifest["failedSymbols"]:
                        manifest["failedSymbols"].append(s)
            manifest["chunks"].append(entry)
            manifest["completedChunks"] = sum(1 for c in manifest["chunks"] if c.get("complete") is True)
            _write_collection_checkpoint(out_root, manifest, plan)
        manifest["complete"] = not manifest["incompleteChunks"] and manifest["completedChunks"] == len(plan["chunks"])
    finally:
        _write_collection_checkpoint(out_root, manifest, plan)
        if has_sigterm and prev_sigterm is not None:
            try:
                signal.signal(signal.SIGTERM, prev_sigterm)
            except ValueError:
                pass

    return manifest

def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(prog="research.mxm_unified_workflow_helpers")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p_ver = sub.add_parser("verify-custody-archive")
    p_ver.add_argument("--archive-dir", required=True)
    p_ver.add_argument("--manifest", default="")
    p_ver.add_argument("--out", default="")

    p_probe = sub.add_parser("audit-runtime-isolation-probe")
    p_probe.add_argument("--repo-root", default=".")
    p_probe.add_argument("--out", required=True)

    p_col = sub.add_parser("run-resumable-collection")
    p_col.add_argument("--recipient", required=True)
    p_col.add_argument("--out", required=True)
    p_col.add_argument("--resume-dir", default="")

    args = ap.parse_args(argv)
    if args.cmd == "verify-custody-archive":
        mpath = Path(args.manifest) if args.manifest.strip() else None
        receipt = verify_custody_archive(Path(args.archive_dir), mpath)
        payload = json.dumps(receipt, indent=2) + "\n"
        if args.out:
            outp = Path(args.out)
            outp.parent.mkdir(parents=True, exist_ok=True)
            outp.write_text(payload, encoding="utf-8")
        print(payload, end="")
        return 0

    if args.cmd == "audit-runtime-isolation-probe":
        receipt = audit_runtime_isolation_probe(Path(args.repo_root))
        outp = Path(args.out)
        outp.parent.mkdir(parents=True, exist_ok=True)
        outp.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(receipt, indent=2))
        return 0

    if args.cmd == "run-resumable-collection":
        plan = json.loads(os.environ["MXM_UNIFIED_PLAN"])
        rdir = Path(args.resume_dir) if args.resume_dir.strip() else None
        receipt = run_resumable_collection(plan, Path(args.recipient), Path(args.out), resume_dir=rdir)
        print(json.dumps(receipt, indent=2))
        if receipt.get("complete") is not True:
            print("MXM_COLLECTION_INCOMPLETE:incompleteChunks=" + ",".join(str(i) for i in receipt.get("incompleteChunks", []))
                  + ";failedSymbols=" + ",".join(receipt.get("failedSymbols", [])), file=sys.stderr)
            return 3
        return 0

    raise SystemExit(f"UNKNOWN_CMD:{args.cmd}")


if __name__ == "__main__":
    raise SystemExit(main())
