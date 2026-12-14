#!/usr/bin/env python3
"""Enforce Unity repo invariants, required checks, and agent doc budgets."""
from __future__ import annotations

import argparse
import re
import subprocess
import sys
from pathlib import Path
from urllib.parse import unquote

FORBIDDEN_TOP_DIRS = {
    "Library",
    "Temp",
    "Obj",
    "Builds",
    "build",
    "Logs",
    "UserSettings",
    ".utmp",
}
FORBIDDEN_EXTS = {
    ".apk",
    ".aab",
    ".keystore",
    ".jks",
    ".pem",
    ".key",
    ".p12",
    ".pfx",
    ".env",
}
CREDENTIAL_RE = re.compile(
    rb"(gh[pousr]_[A-Za-z0-9]{20,}|sk-[A-Za-z0-9_-]{20,}|AKIA[0-9A-Z]{16}"
    rb"|-----BEGIN (?:RSA |OPENSSH |EC |DSA )?PRIVATE KEY-----)"
)
CREDENTIAL_SKIP = {
    "Tools/01_publish_release.py",
    "Tools/05_repo_lint.py",
    "Tools/06_repo_lint_checks.py",
}
PERSONAL_PATH_RE = re.compile(
    r"(/Users/[A-Za-z0-9._-]+/|C:\\{1,2}Users\\{1,2}|proxyPort\s*[=:]\s*\d{4})"
)
CODE_PATH_SKIP = {
    "Tools/05_repo_lint.py",
    "Tools/06_repo_lint_checks.py",
}
REQUIRED_CHECKS = [
    "Assets/Editor/AeroHandRayChecks.cs",
    "Assets/Editor/AeroHandBackChecks.cs",
    "Assets/Editor/AeroSkyChecks.cs",
    "Assets/Editor/AeroEditMode024Checks.cs",
    "Assets/Editor/AeroGlassOpacity026Checks.cs",
    "Assets/Editor/AeroFinalChecks.cs",
    "Tools/01_publish_release.py",
    "Tools/04_release_manifest_checks.py",
]
ACTIVE_LINK_DOCS = [
    "AGENTS.md",
    "README.md",
    "DESIGN.md",
    "Docs/01_运行与验证.md",
    "Assets/AeroUI/README.md",
]
MAX_AGENTS_BYTES = 1800
MAX_DESIGN_BYTES = 3500
DOC_NAME_RE = re.compile(r"^\d{2}_.+\.md$")
FENCE_RE = re.compile(r"```.*?```", re.DOTALL)
INLINE_CODE_RE = re.compile(r"`[^`\n]+`")
MD_LINK_RE = re.compile(r"!?\[[^\]]*\]\(([^)]+)\)")


def _list_repo_files(root: Path, use_git: bool) -> list[str]:
    if use_git:
        out = subprocess.run(
            ["git", "-C", str(root), "ls-files", "-z"],
            check=True,
            capture_output=True,
        ).stdout
        return [p.decode("utf-8") for p in out.split(b"\0") if p]
    files = []
    for p in root.rglob("*"):
        if not p.is_file():
            continue
        rel = p.relative_to(root).as_posix()
        if rel.startswith(".git/"):
            continue
        files.append(rel)
    return sorted(files)


def _check_meta_pairing(root: Path, tracked: list[str], errors: list[str]) -> None:
    tracked_set = set(tracked)
    asset_dirs: set[str] = set()
    for rel in tracked:
        if not rel.startswith("Assets/"):
            continue
        parts = Path(rel).parts
        for idx in range(2, len(parts)):
            asset_dirs.add("/".join(parts[:idx]))
        if rel.endswith(".meta"):
            target = rel[:-5]
            target_path = root / target
            if not target_path.exists():
                errors.append(f"Orphan .meta (target missing on disk): {rel}")
            elif target_path.is_file() and target not in tracked_set:
                errors.append(f"Orphan .meta (target file untracked): {rel}")
            elif target_path.is_dir():
                prefix = target + "/"
                if not any(item.startswith(prefix) for item in tracked):
                    errors.append(f"Orphan directory .meta (no tracked children): {rel}")
        else:
            meta = rel + ".meta"
            if meta not in tracked_set:
                errors.append(f"Missing tracked .meta for file: {rel}")
            elif not (root / meta).is_file():
                errors.append(f"Missing .meta on disk for file: {rel}")

    for asset_dir in sorted(asset_dirs):
        meta = asset_dir + ".meta"
        if meta not in tracked_set:
            errors.append(f"Missing tracked .meta for directory: {asset_dir}")
        elif not (root / meta).is_file():
            errors.append(f"Missing .meta on disk for directory: {asset_dir}")


def _check_forbidden_and_secrets(root: Path, tracked: list[str], errors: list[str]) -> None:
    for rel in tracked:
        top = rel.split("/", 1)[0]
        if top in FORBIDDEN_TOP_DIRS:
            errors.append(f"Forbidden tracked build/cache path: {rel}")
        path = root / rel
        name = path.name
        if name == ".env" or name.startswith(".env.") or path.suffix.lower() in FORBIDDEN_EXTS:
            errors.append(f"Forbidden tracked artifact/secret file: {rel}")
        if rel in CREDENTIAL_SKIP or not path.is_file():
            continue
        data = path.read_bytes()
        if b"\0" not in data[:8192] and CREDENTIAL_RE.search(data):
            errors.append(f"Possible credential in tracked file: {rel}")


def _check_code_hygiene(root: Path, errors: list[str]) -> None:
    candidates: list[Path] = []
    assets_dir = root / "Assets"
    if assets_dir.is_dir():
        candidates.extend(sorted(assets_dir.rglob("*.cs")))
    tools_dir = root / "Tools"
    if tools_dir.is_dir():
        candidates.extend(sorted(tools_dir.glob("*.py")))
    for path in candidates:
        rel = path.relative_to(root).as_posix()
        if rel in CODE_PATH_SKIP:
            continue
        text = path.read_text(encoding="utf-8", errors="ignore")
        match = PERSONAL_PATH_RE.search(text)
        if match:
            errors.append(f"Hardcoded personal path or proxy port ({match.group(0)}) in {rel}")


def _check_invariants(root: Path, errors: list[str]) -> None:
    pv = root / "ProjectSettings/ProjectVersion.txt"
    if not pv.is_file():
        errors.append("Missing ProjectSettings/ProjectVersion.txt")
    elif "m_EditorVersion: 6000.6." not in pv.read_text(encoding="utf-8", errors="ignore"):
        errors.append("ProjectSettings/ProjectVersion.txt does not target Unity 6000.6.x")

    build_cs = root / "Assets/Editor/AeroUiBuild.cs"
    if not build_cs.is_file():
        errors.append("Missing Assets/Editor/AeroUiBuild.cs")
    else:
        txt = build_cs.read_text(encoding="utf-8", errors="ignore")
        for token in ("AndroidApplicationEntry.Activity", "AEROPULSE_ARCHIVE_DIR"):
            if token not in txt:
                errors.append(f"Assets/Editor/AeroUiBuild.cs missing required token: {token}")

    gradle_cs = root / "Assets/Editor/AeroGradleBuildSettings.cs"
    if not gradle_cs.is_file():
        errors.append("Missing Assets/Editor/AeroGradleBuildSettings.cs")
    elif "AEROPULSE_GRADLE_PROXY_PORT" not in gradle_cs.read_text(encoding="utf-8", errors="ignore"):
        errors.append("Assets/Editor/AeroGradleBuildSettings.cs missing AEROPULSE_GRADLE_PROXY_PORT")

    tokens_cs = root / "Assets/AeroUI/AeroUiTokens.cs"
    if not tokens_cs.is_file():
        errors.append("Missing Assets/AeroUI/AeroUiTokens.cs")
    else:
        txt = tokens_cs.read_text(encoding="utf-8", errors="ignore")
        for sym in ("PanelWidth", "PanelHeight", "Ink", "Mint"):
            if sym not in txt:
                errors.append(f"Assets/AeroUI/AeroUiTokens.cs missing token symbol: {sym}")

    for req in REQUIRED_CHECKS:
        if not (root / req).is_file():
            errors.append(f"Missing required check/tool file: {req}")


def _extract_relative_links(text: str) -> list[str]:
    cleaned = FENCE_RE.sub("", text)
    cleaned = INLINE_CODE_RE.sub("", cleaned)
    targets = []
    for match in MD_LINK_RE.finditer(cleaned):
        raw = match.group(1).strip()
        if raw.startswith("<") and ">" in raw:
            target = raw[1:raw.index(">")].strip()
        else:
            target = raw.split()[0]
        if not target or target.startswith("#"):
            continue
        if re.match(r"^[a-zA-Z][a-zA-Z0-9+.-]*:", target):
            continue
        target = target.split("#", 1)[0]
        if target:
            targets.append(unquote(target))
    return targets


def _check_docs(root: Path, errors: list[str]) -> None:
    agents = root / "AGENTS.md"
    if not agents.is_file():
        errors.append("Missing AGENTS.md")
    elif agents.stat().st_size > MAX_AGENTS_BYTES:
        errors.append(f"AGENTS.md exceeds {MAX_AGENTS_BYTES} bytes ({agents.stat().st_size})")

    design = root / "DESIGN.md"
    if not design.is_file():
        errors.append("Missing DESIGN.md")
    elif design.stat().st_size > MAX_DESIGN_BYTES:
        errors.append(f"DESIGN.md exceeds {MAX_DESIGN_BYTES} bytes ({design.stat().st_size})")

    for rel in ACTIVE_LINK_DOCS:
        doc = root / rel
        if not doc.is_file():
            errors.append(f"Missing active doc: {rel}")
            continue
        text = doc.read_text(encoding="utf-8", errors="ignore")
        for target in _extract_relative_links(text):
            resolved = (doc.parent / target).resolve()
            if not resolved.exists():
                errors.append(f"Broken relative markdown link in {rel}: {target}")

    docs_dir = root / "Docs"
    if docs_dir.is_dir():
        for md in sorted(docs_dir.glob("*.md")):
            if not DOC_NAME_RE.match(md.name):
                errors.append(f"Top-level Docs markdown violates NN_name.md pattern: Docs/{md.name}")


def lint_repo(root: Path, use_git: bool = True) -> list[str]:
    root = root.resolve()
    errors: list[str] = []
    tracked = _list_repo_files(root, use_git=use_git)
    _check_meta_pairing(root, tracked, errors)
    _check_forbidden_and_secrets(root, tracked, errors)
    _check_code_hygiene(root, errors)
    _check_invariants(root, errors)
    _check_docs(root, errors)
    return errors


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--no-git", action="store_true", help="Walk files instead of git ls-files")
    args = parser.parse_args()
    errors = lint_repo(args.root, use_git=not args.no_git)
    if errors:
        for err in errors:
            print(f"FAIL: {err}", file=sys.stderr)
        print(f"Repo lint failed with {len(errors)} error(s).", file=sys.stderr)
        return 1
    print(f"PASS: repo lint clean ({args.root})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
