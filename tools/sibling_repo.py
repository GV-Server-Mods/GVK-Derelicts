"""Find a sibling repo (GVK_Suspension and the like) from this repo, in the main checkout or an Orca workspace.

In the main checkout the siblings sit next to the repo root. In an Orca workspace the root's parent holds only other
workspaces, so the lookup falls back to the parent of the main checkout, which git reports through its common dir.
"""
import subprocess
from pathlib import Path


def main_checkout_parent(root):
    """The folder holding the main checkout, or None when git can't say (not a repo, git missing)."""
    try:
        out = subprocess.run(["git", "-C", str(root), "rev-parse", "--path-format=absolute", "--git-common-dir"],
                             capture_output=True, text=True, check=True).stdout.strip()
    except (OSError, subprocess.CalledProcessError):
        return None
    return Path(out).parent.parent if out else None


def sibling_repo(root, name):
    """Path of the sibling repo `name`: next to `root` first, else next to the main checkout. Exits with the paths tried
    when it is in neither place."""
    tried = [Path(root).parent / name]
    if not tried[0].is_dir():
        fallback = main_checkout_parent(root)
        if fallback is not None and fallback / name not in tried:
            tried.append(fallback / name)
    for path in tried:
        if path.is_dir():
            return path
    raise SystemExit(f"Sibling repo {name} not found; tried: " + ", ".join(str(p) for p in tried))
