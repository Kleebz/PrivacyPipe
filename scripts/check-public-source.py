#!/usr/bin/env python3
"""Supplemental local source/history scan. Never print matched values or read ignored local data."""
import argparse
import pathlib
import re
import subprocess
import sys

MAX_BYTES = 8 * 1024 * 1024
RULES = {
    "private-key marker": rb"-----BEGIN (?:RSA |EC |OPENSSH |DSA |PGP )?PRIVATE " + rb"KEY-----",
    "recognized token format": rb"(?<![A-Za-z0-9])(?:gh[pousr]_[A-Za-z0-9]{28,}|github_pat_[A-Za-z0-9_]{45,}|sk-[A-Za-z0-9_-]{30,}|AKIA[A-Z0-9]{16})(?![A-Za-z0-9])",
    "credential literal": rb"""(?i)(?:password|token|api[_-]?key|client[_-]?secret)\s*[:=]\s*["'][A-Za-z0-9_+/=-]{24,}["']""",
    "personal absolute path": rb"/home/(?!runner/|user/|pwuser/)[a-z][a-z0-9_-]+/|/Users/[A-Za-z0-9_-]+/|[A-Za-z]:[\\/]Users[\\/][A-Za-z0-9_-]+[\\/]",
}
EMAIL = re.compile(rb"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")
PHONE = re.compile(rb"(?<!\d)\+1\d{10}(?!\d)")
PROTECTED_SUFFIX = {
    ".token", ".pem", ".key", ".pfx", ".p12", ".kdbx", ".ppb", ".ppx",
    ".db", ".sqlite", ".sqlite3", ".dump",
}

def findings(data: bytes):
    if b"\0" in data:
        yield 0, "binary file requires manual review"
        return
    for reason, pattern in RULES.items():
        for match in re.finditer(pattern, data):
            yield data.count(b"\n", 0, match.start()) + 1, reason
    for match in EMAIL.finditer(data):
        domain = match.group().rsplit(b"@", 1)[-1].lower()
        if not (domain.endswith((b".invalid", b".example")) or domain in
                (b"example.com", b"example.org", b"example.net")):
            yield data.count(b"\n", 0, match.start()) + 1, "non-fixture email"
    # NANPA reserves 555-0100 through 555-0199 as nonworking fictional numbers.
    for match in PHONE.finditer(data):
        if not re.fullmatch(rb"\+1\d{3}55501\d{2}", match.group()):
            yield data.count(b"\n", 0, match.start()) + 1, "non-reserved NANP phone format"

def git(*args):
    return subprocess.check_output(["git", *args])

def protected_name(path):
    name = pathlib.PurePosixPath(path).name.lower()
    return (pathlib.PurePosixPath(name).suffix in PROTECTED_SUFFIX or
            (name.startswith(".env") and name != ".env.example") or
            name == "secrets.json" or name.startswith("appsettings.local."))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        assert not list(findings(b"Fictional contact: example@fixture.invalid"))
        assert list(findings(b"-----BEGIN " + b"PRIVATE KEY-----"))[0][1] == "private-key marker"
        assert list(findings(b"gh" + b"p_" + b"x"*36))[0][1] == "recognized token format"
        assert list(findings(b"contact@" + b"not-a-fixture.test"))[0][1] == "non-fixture email"
        assert not list(findings(b"+1" + b"2025550100"))
        assert list(findings(b"+1" + b"0"*10))[0][1] == "non-reserved NANP phone format"
        assert protected_name("profile.ppb") and not protected_name("Token.cs")
        print("Public-source scan self-check passed.")
        return 0

    root = pathlib.Path(git("rev-parse", "--show-toplevel").decode().strip())
    errors = 0
    checked = 0
    def report(path, line, reason):
        nonlocal errors
        errors += 1
        # Paths are JSON-escaped to prevent terminal escape sequences from untrusted filenames.
        import json
        print(f"{json.dumps(path, ensure_ascii=True)}:{line}: {reason}", file=sys.stderr)

    for raw in sorted(set(git("ls-files", "--cached", "--others", "--exclude-standard", "-z").split(b"\0"))):
        if not raw:
            continue
        path = raw.decode("utf-8", errors="surrogateescape")
        file = root / path
        if not file.exists() and not file.is_symlink():
            continue  # Tracked deletion; history is still checked below.
        if file.is_symlink() or not file.is_file():
            report(path, 0, "non-regular candidate")
            continue
        if protected_name(path):
            report(path, 0, "protected filename")
        if file.stat().st_size > MAX_BYTES:
            report(path, 0, "oversize candidate requires manual review")
            continue
        checked += 1
        for line, reason in findings(file.read_bytes()):
            report(path, line, reason)

    # Inspect index changes too, even if the working tree has since been edited.
    staged = set(git("diff", "--cached", "--name-only", "--diff-filter=ACMRT", "-z").split(b"\0"))
    index_checked = 0
    for entry in git("ls-files", "--stage", "-z").split(b"\0"):
        if not entry:
            continue
        header, raw_path = entry.split(b"\t", 1)
        mode, blob, stage = header.decode().split()
        path = raw_path.decode("utf-8", errors="surrogateescape")
        label = f"index:{path}"
        if stage != "0":
            report(label, 0, "unmerged index entry requires review")
            continue
        if raw_path not in staged:
            continue
        if mode not in ("100644", "100755"):
            report(label, 0, "non-regular index entry")
            continue
        if protected_name(path):
            report(label, 0, "protected index filename")
        if int(git("cat-file", "-s", blob)) > MAX_BYTES:
            report(label, 0, "oversize index blob requires manual review")
            continue
        index_checked += 1
        for line, reason in findings(git("cat-file", "blob", blob)):
            report(label, line, reason)

    # Also examine unique blobs reachable from HEAD, not private ignored files or Git configuration.
    history = 0
    reviewed = 0
    # Exact existing baseline blob/line only: an intentionally incorrect test credential
    # verified from IncorrectCredentialsProduceClearRedactedFailure. Never exempt new content.
    historical_fixture = ("326d3e38ffd3039dfd1d7c0f99052935395f7db2",
                          "tests/PrivacyPipe.Infrastructure.Tests/PersistenceIntegrationTests.cs",
                          70, "credential literal")
    seen = set()
    for commit in git("rev-list", "HEAD").decode().splitlines():
        for entry in git("ls-tree", "-r", "-z", commit).split(b"\0"):
            if not entry:
                continue
            header, raw_path = entry.split(b"\t", 1)
            mode, kind, blob = header.decode().split()
            path = raw_path.decode("utf-8", errors="surrogateescape")
            label = f"{commit[:12]}:{path}"
            if mode not in ("100644", "100755") or kind != "blob":
                report(label, 0, "non-regular historical entry")
                continue
            if protected_name(path):
                report(label, 0, "protected historical filename")
            if blob in seen:
                continue
            seen.add(blob)
            if int(git("cat-file", "-s", blob)) > MAX_BYTES:
                report(label, 0, "oversize historical blob requires manual review")
                continue
            history += 1
            for line, reason in findings(git("cat-file", "blob", blob)):
                if (blob, path, line, reason) == historical_fixture:
                    reviewed += 1
                else:
                    report(label, line, reason)
    print(f"Scanned {checked} candidate files, {index_checked} changed index blobs and {history} unique historical blobs; {errors} unresolved findings, {reviewed} reviewed historical fixture matches.")
    print("Supplemental scan only; human review of content, image notices and author metadata is required.")
    return 1 if errors else 0

if __name__ == "__main__":
    sys.exit(main())
