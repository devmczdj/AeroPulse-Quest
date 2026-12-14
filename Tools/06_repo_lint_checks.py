#!/usr/bin/env python3
"""Unit tests for Tools/05_repo_lint.py."""
from __future__ import annotations

import importlib.util
import subprocess
import tempfile
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("repo_lint", REPO_ROOT / "Tools/05_repo_lint.py")
REPO_LINT = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
SPEC.loader.exec_module(REPO_LINT)

REQUIRED_EDITOR_CHECKS = [
    "Assets/Editor/AeroHandRayChecks.cs",
    "Assets/Editor/AeroHandBackChecks.cs",
    "Assets/Editor/AeroSkyChecks.cs",
    "Assets/Editor/AeroEditMode024Checks.cs",
    "Assets/Editor/AeroGlassOpacity026Checks.cs",
    "Assets/Editor/AeroFinalChecks.cs",
]


def _write_with_meta(root: Path, rel: str, content: str) -> None:
    path = root / rel
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(content, encoding="utf-8")
    if rel.startswith("Assets/") and not rel.endswith(".meta"):
        (root / (rel + ".meta")).write_text("fileFormatVersion: 2\nguid: 00000000000000000000000000000001\n", encoding="utf-8")
        parts = Path(rel).parts
        for idx in range(2, len(parts)):
            dmeta = root / ("/".join(parts[:idx]) + ".meta")
            if not dmeta.exists():
                dmeta.write_text("fileFormatVersion: 2\nfolderAsset: yes\n", encoding="utf-8")


def _build_valid_fixture(root: Path) -> None:
    subprocess.run(["git", "-C", str(root), "init", "-q"], check=True)
    _write_with_meta(root, "ProjectSettings/ProjectVersion.txt", "m_EditorVersion: 6000.6.9f1\n")
    _write_with_meta(
        root,
        "Assets/AeroUI/AeroUiTokens.cs",
        "public static class AeroUiTokens { public const float PanelWidth = 760f; public const float PanelHeight = 430f; public static readonly int Ink = 1; public static readonly int Mint = 2; }\n",
    )
    _write_with_meta(root, "Assets/AeroUI/README.md", "# AeroUI\n[Design](../../DESIGN.md)\n")
    _write_with_meta(
        root,
        "Assets/Editor/AeroUiBuild.cs",
        "// AndroidApplicationEntry.Activity AEROPULSE_ARCHIVE_DIR\n",
    )
    _write_with_meta(
        root,
        "Assets/Editor/AeroGradleBuildSettings.cs",
        "// AEROPULSE_GRADLE_PROXY_PORT\n",
    )
    for chk in REQUIRED_EDITOR_CHECKS:
        _write_with_meta(root, chk, "public static class Check {}\n")
    _write_with_meta(root, "Tools/01_publish_release.py", "# publish\n")
    _write_with_meta(root, "Tools/04_release_manifest_checks.py", "# test\n")
    _write_with_meta(root, "AGENTS.md", "# Agents\nRead [README](README.md).\n")
    _write_with_meta(root, "DESIGN.md", "# Design\nSee [Tokens](Assets/AeroUI/AeroUiTokens.cs).\n")
    _write_with_meta(root, "README.md", "# Repo\nSee [Run](Docs/01_运行与验证.md).\n")
    _write_with_meta(root, "Docs/01_运行与验证.md", "# Run\nBack to [README](../README.md).\n")
    subprocess.run(["git", "-C", str(root), "add", "-A"], check=True)


class RepoLintChecks(unittest.TestCase):
    def test_real_repo_passes(self) -> None:
        errors = REPO_LINT.lint_repo(REPO_ROOT)
        self.assertEqual(errors, [], f"Unexpected lint errors in real repo: {errors}")

    def test_fixture_baseline_passes(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            self.assertEqual(REPO_LINT.lint_repo(root), [])

    def test_catches_missing_meta(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            p = root / "Assets/Foo.cs"
            p.write_text("class Foo {}\n", encoding="utf-8")
            subprocess.run(["git", "-C", str(root), "add", "Assets/Foo.cs"], check=True)
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("Missing tracked .meta for file: Assets/Foo.cs" in e for e in errors), errors)

    def test_catches_orphan_meta(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            (root / "Assets/Ghost.cs.meta").write_text("fileFormatVersion: 2\n", encoding="utf-8")
            subprocess.run(["git", "-C", str(root), "add", "Assets/Ghost.cs.meta"], check=True)
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("Orphan .meta" in e and "Assets/Ghost.cs.meta" in e for e in errors), errors)

    def test_catches_forbidden_apk(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            (root / "Builds").mkdir(exist_ok=True)
            (root / "Builds/test.apk").write_bytes(b"PK\x03\x04")
            subprocess.run(["git", "-C", str(root), "add", "-f", "Builds/test.apk"], check=True)
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("Forbidden tracked" in e and "Builds/test.apk" in e for e in errors), errors)

    def test_catches_leaked_secret(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            token = "ghp_" + "A" * 24
            (root / "Docs/secret.txt").write_text(f"token={token}\n", encoding="utf-8")
            subprocess.run(["git", "-C", str(root), "add", "Docs/secret.txt"], check=True)
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("Possible credential" in e and "Docs/secret.txt" in e for e in errors), errors)

    def test_catches_hardcoded_personal_path(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            _write_with_meta(root, "Assets/Test.cs", 'class Test { string p = "/Users/alice/foo"; }\n')
            subprocess.run(["git", "-C", str(root), "add", "-A"], check=True)
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("Hardcoded personal path" in e and "Assets/Test.cs" in e for e in errors), errors)

    def test_catches_broken_markdown_link(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            (root / "README.md").write_text("# Repo\nBroken [Missing](Docs/missing.md)\n", encoding="utf-8")
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("Broken relative markdown link in README.md" in e for e in errors), errors)

    def test_catches_oversized_agents_md(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            (root / "AGENTS.md").write_text("# Agents\n" + ("x" * 2000), encoding="utf-8")
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("AGENTS.md exceeds" in e for e in errors), errors)

    def test_catches_missing_required_check(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            _build_valid_fixture(root)
            (root / "Assets/Editor/AeroSkyChecks.cs").unlink()
            (root / "Assets/Editor/AeroSkyChecks.cs.meta").unlink()
            subprocess.run(["git", "-C", str(root), "add", "-A"], check=True)
            errors = REPO_LINT.lint_repo(root)
            self.assertTrue(any("Missing required check/tool file: Assets/Editor/AeroSkyChecks.cs" in e for e in errors), errors)


if __name__ == "__main__":
    unittest.main()
