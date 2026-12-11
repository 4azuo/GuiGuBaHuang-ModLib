#!/usr/bin/env python3
"""
Security scan of a mod repository (the reusable workflow .github/workflows/security.yml of ModLib runs it; it also runs
locally: python GuiGuBaHuang-ModLib/scripts/security/scan-suspicious.py --root .).

What it looks for (no dependency, Python 3.8+):
- Source (*.cs of the repository, submodules / bin / obj left out): patterns of behaviour a game mod should not need or
  must justify - starting processes, network, loading code at run time, native calls, the registry, key hooks, coin
  mining (pool / miner names), long encoded payloads.
- The DLLs the mod ships, its own (default: MOD_*.dll, ModLib.dll): the same indicators read from the .NET metadata
  (type / member names of the #Strings heap, literals of the #US heap) - the DLL is what the players run, the source
  alone does not prove it.
- The third-party DLLs shipped with it (Newtonsoft.Json, Mono.Cecil...): their SHA-256 must be one already known
  (a swapped library is caught).

Known and accepted findings are listed in the repository (default .github/security/allowlist.txt, lines
"<file>|<indicator>", a source file by its path, a DLL by its name; '#' comments) and the known hashes in
.github/security/third-party.sha256 ("<sha256>  <dll name>"). A finding not listed fails the scan (exit 1) with a
GitHub annotation. --update writes the current findings and hashes into both files (review the diff before committing:
every new line is something to check).
"""
import argparse
import fnmatch
import hashlib
import os
import re
import subprocess
import sys

# indicator -> regex of the source (C#)
SOURCE_RULES = {
    "process-start": r"\bProcess\s*\.\s*Start\b|\bProcessStartInfo\b",
    "network-http": r"\bHttpClient\b|\bWebClient\b|\bHttpWebRequest\b|\bWebRequest\s*\.\s*Create\b|\bUnityWebRequest\b",
    "network-socket": r"\bTcpClient\b|\bUdpClient\b|\bTcpListener\b|\bnew\s+Socket\s*\(",
    "dynamic-code": r"\bAssembly\s*\.\s*Load\s*\(|\bAssembly\s*\.\s*LoadFrom\b|\bAssembly\s*\.\s*LoadFile\b|\bCSharpCodeProvider\b|\bCompileAssemblyFrom\w+|\bSystem\.Reflection\.Emit\b",
    "native-call": r"\bDllImport\b|\bkernel32\b|\bVirtualAlloc\b|\bCreateRemoteThread\b|\bWriteProcessMemory\b",
    "registry": r"\bRegistry\s*\.\s*(CurrentUser|LocalMachine|ClassesRoot|Users)\b|\bRegistryKey\b",
    "key-hook": r"\bGetAsyncKeyState\b|\bSetWindowsHookEx\b",
    # case-sensitive (a variable randomX is not the RandomX algorithm)
    "coin-mining": r"stratum\+(tcp|ssl)|\b(xmrig|XMRig|monero|Monero|cryptonight|CryptoNight|RandomX|nicehash|NiceHash|minergate|coinhive|CoinHive|ethminer)\b",
    "encoded-payload": r"\"[A-Za-z0-9+/]{400,}={0,2}\"",
}

# indicator -> exact names in the #Strings heap of the metadata (type / member / module names)
DLL_NAMES = {
    "process-start": [b"ProcessStartInfo"],
    "network-http": [b"HttpClient", b"WebClient", b"HttpWebRequest", b"UnityWebRequest"],
    "network-socket": [b"TcpClient", b"UdpClient", b"TcpListener", b"Socket"],
    "dynamic-code": [b"CSharpCodeProvider", b"CompileAssemblyFromSource", b"LoadFrom", b"LoadFile", b"System.Reflection.Emit"],
    "native-call": [b"kernel32", b"kernel32.dll", b"VirtualAlloc", b"CreateRemoteThread", b"WriteProcessMemory"],
    "registry": [b"RegistryKey", b"Microsoft.Win32"],
    "key-hook": [b"GetAsyncKeyState", b"SetWindowsHookEx"],
}
# indicator -> words searched in the literals (#US heap, UTF-16) and in the raw bytes (ASCII)
DLL_WORDS = {
    "coin-mining": ["stratum+tcp", "stratum+ssl", "xmrig", "XMRig", "monero", "Monero", "cryptonight", "CryptoNight", "RandomX", "nicehash", "NiceHash", "minergate", "coinhive", "CoinHive", "ethminer"],
}

SKIP_DIRS = {".git", "bin", "obj", "node_modules", ".vs", ".idea", "logs", ".translate-cache"}


def rel(root, path):
    return os.path.relpath(path, root).replace("\\", "/")


def submodule_dirs(root):
    """The submodules of the repository (scanned by their own repository)."""
    rs = set()
    gm = os.path.join(root, ".gitmodules")
    if os.path.isfile(gm):
        for line in open(gm, encoding="utf-8", errors="ignore"):
            m = re.match(r"\s*path\s*=\s*(.+)", line)
            if m:
                rs.add(m.group(1).strip().replace("\\", "/"))
    return rs


def walk(root, skip):
    """The files of the repository: the ones git tracks when it is a git repository (what CI sees), else every file."""
    try:
        out = subprocess.run(["git", "-C", root, "ls-files", "-z"], capture_output=True, check=True).stdout
        for f in out.decode("utf-8", "ignore").split("\0"):
            if not f or any(f == s or f.startswith(s + "/") for s in skip) or any(part in SKIP_DIRS for part in f.split("/")[:-1]):
                continue
            p = os.path.join(root, f)
            if os.path.isfile(p):
                yield p
        return
    except (OSError, subprocess.CalledProcessError):
        pass
    for d, dirs, files in os.walk(root):
        r = rel(root, d)
        dirs[:] = [x for x in dirs if x not in SKIP_DIRS and (r + "/" + x if r != "." else x) not in skip]
        for f in files:
            yield os.path.join(d, f)


def scan_source(root, skip):
    found = set()
    rules = {k: re.compile(v) for k, v in SOURCE_RULES.items()}
    for p in walk(root, skip):
        if not p.endswith(".cs"):
            continue
        try:
            text = open(p, encoding="utf-8", errors="ignore").read()
        except OSError:
            continue
        for k, rx in rules.items():
            m = rx.search(text)
            if m:
                line = text.count("\n", 0, m.start()) + 1
                found.add((rel(root, p), k, line))
    return found


def metadata_heaps(data):
    """The #Strings and #US heaps of a .NET assembly (empty when not one)."""
    i = data.find(b"BSJB")
    if i < 0:
        return b"", b""
    try:
        vlen = int.from_bytes(data[i + 12:i + 16], "little")
        p = i + 16 + vlen + 2
        n = int.from_bytes(data[p:p + 2], "little")
        p += 2
        heaps = {}
        for _ in range(n):
            off = int.from_bytes(data[p:p + 4], "little")
            size = int.from_bytes(data[p + 4:p + 8], "little")
            p += 8
            e = data.index(b"\0", p)
            name = data[p:e].decode("ascii", "ignore")
            p = (e + 4) & ~3
            heaps[name] = data[i + off:i + off + size]
        return heaps.get("#Strings", b""), heaps.get("#US", b"")
    except (ValueError, IndexError):
        return b"", b""


def scan_dll(path):
    data = open(path, "rb").read()
    strings, us = metadata_heaps(data)
    names = set(strings.split(b"\0"))
    found = set()
    for k, words in DLL_NAMES.items():
        for w in words:
            if w in names:
                found.add(k)
    lus = us.decode("utf-16-le", "ignore")
    for k, words in DLL_WORDS.items():
        for w in words:
            if w.encode() in data or w in lus:
                found.add(k)
    return found


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


def read_list(path):
    if not os.path.isfile(path):
        return set()
    return {l.strip() for l in open(path, encoding="utf-8") if l.strip() and not l.lstrip().startswith("#")}


def annotate(kind, file, msg, line=None):
    if os.environ.get("GITHUB_ACTIONS"):
        loc = f"file={file}" + (f",line={line}" if line else "")
        print(f"::{kind} {loc}::{msg}")
    else:
        print(f"[{kind}] {file}{':' + str(line) if line else ''}: {msg}")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--root", default=".")
    ap.add_argument("--own-dll", action="append", default=None, help="glob of the mod's own DLLs (file name), repeatable; default MOD_*.dll, ModLib.dll")
    ap.add_argument("--allowlist", default=".github/security/allowlist.txt")
    ap.add_argument("--hashes", default=".github/security/third-party.sha256")
    ap.add_argument("--update", action="store_true", help="write the current findings and hashes into the lists")
    a = ap.parse_args()
    root = os.path.abspath(a.root)
    own = a.own_dll or ["MOD_*.dll", "ModLib.dll"]
    skip = submodule_dirs(root)

    findings = {}  # "<file>|<indicator>" -> (file, line, indicator)
    for f, k, line in scan_source(root, skip):
        findings[f"{f}|{k}"] = (f, line, k)
    hashes = {}  # "<sha>  <name>" -> path
    dlls = [p for p in walk(root, skip) if p.lower().endswith(".dll")]
    lfs = 0
    for p in dlls:
        name = os.path.basename(p)
        with open(p, "rb") as f:
            if f.read(40).startswith(b"version https://git-lfs"):
                # a Git LFS pointer (checked out without LFS): nothing to scan here
                lfs += 1
                annotate("notice", rel(root, p), "security scan: a Git LFS pointer, not scanned (checkout with lfs: true to scan it)")
                continue
        if any(fnmatch.fnmatch(name, g) for g in own):
            for k in scan_dll(p):
                findings[f"{name}|{k}"] = (rel(root, p), None, k)
        else:
            hashes[f"{sha256(p)}  {name}"] = rel(root, p)

    allow_path = os.path.join(root, a.allowlist)
    hash_path = os.path.join(root, a.hashes)
    if a.update:
        os.makedirs(os.path.dirname(allow_path), exist_ok=True)
        with open(allow_path, "w", encoding="utf-8", newline="\n") as w:
            w.write("# Accepted findings of scan-suspicious.py: <file or DLL name>|<indicator>. Every line was reviewed:\n"
                    "# say why next to a group of lines (a comment). A new finding fails the security workflow.\n")
            for key in sorted(findings):
                w.write(key + "\n")
        with open(hash_path, "w", encoding="utf-8", newline="\n") as w:
            w.write("# SHA-256 of the third-party DLLs shipped with the mod (scan-suspicious.py --update). A DLL with another hash\n"
                    "# (a new version, or a swapped file) fails the security workflow until listed here.\n")
            for key in sorted(set(hashes)):
                w.write(key + "\n")
        print(f"written: {len(findings)} findings, {len(set(hashes))} hashes")
        return 0

    allowed = read_list(allow_path)
    known = read_list(hash_path)
    bad = 0
    for key, (f, line, k) in sorted(findings.items()):
        if key not in allowed:
            bad += 1
            annotate("error", f, f"security scan: '{k}' not in {a.allowlist} (check it, then list '{key}')", line)
    for key, p in sorted(hashes.items()):
        if key not in known:
            bad += 1
            annotate("error", p, f"security scan: third-party DLL with an unknown SHA-256 ({key.split()[0][:16]}...): not in {a.hashes}")
    summary = os.environ.get("GITHUB_STEP_SUMMARY")
    lines = [f"### Security scan", f"- source files and own DLLs: {len(findings)} finding(s), {sum(1 for k in findings if k in allowed)} accepted",
             f"- third-party DLLs: {len(hashes)} checked" + (f"; {lfs} DLL(s) in Git LFS not checked out, not scanned" if lfs else ""), f"- **{'FAILED' if bad else 'passed'}**: {bad} new finding(s)"]
    if summary:
        with open(summary, "a", encoding="utf-8") as w:
            w.write("\n".join(lines) + "\n")
    print("\n".join(lines))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
