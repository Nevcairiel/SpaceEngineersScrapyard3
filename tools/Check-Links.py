#!/usr/bin/env python3
"""Checks every link between the documents of this repository and of SY-Content, headings too.

    python tools/Check-Links.py

Takes the .md files that git tracks or would add. A link that leads nowhere is printed with
its file and line, and the exit code is then 1. A target has to be in git and written in the
same case, as GitHub asks for both. Links to other websites are not followed, but
those to a file of the two repositories on GitHub are looked up in the working copies.
SY-Content is expected next to this repository.
"""
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPOS = {"SY": ROOT, "SY-Content": os.path.join(os.path.dirname(ROOT), "SY-Content")}
# Their names on GitHub.
HOSTED = {"SpaceEngineersScrapyard3": "SY", "SpaceEngineersScrapyard3Conversion": "SY-Content"}


def files(repo):
    """What git tracks or would add, without what is deleted in the working copy."""
    out = subprocess.run(["git", "-C", REPOS[repo], "ls-files", "-z", "-co", "--exclude-standard"],
                         capture_output=True, check=True).stdout.decode("utf-8")
    return [path for path in out.split("\0") if path and os.path.isfile(os.path.join(REPOS[repo], path))]


def with_folders(paths):
    found = {"."}
    for path in paths:
        while path:
            found.add(path)
            path = os.path.dirname(path)
    return found


def read(path):
    with open(path, encoding="utf-8") as file:
        return file.read()


def anchors(text):
    """The anchors GitHub makes for the headings. The second of the same name gets -1."""
    found, count, fence = set(), {}, False
    for line in text.split("\n"):
        if line.strip().startswith("```"):
            fence = not fence
        heading = None if fence else re.match(r"#{1,6} (.*)", line)
        if heading:
            name = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", heading[1].strip()).lower()
            name = re.sub(r"[^\w\- ]", "", name).replace(" ", "-")
            number = count.get(name, 0)
            count[name] = number + 1
            found.add("%s-%d" % (name, number) if number else name)
    return found


def fault(repo, path, target, known):
    """Why the link leads nowhere, "" if it doesn't, None if it isn't one to check."""
    hosted = re.match(r"https://github\.com/[^/]+/([^/]+)/blob/master/([^#]*)#?(.*)", target)
    if hosted and hosted[1] in HOSTED:
        repo, wanted, anchor = HOSTED[hosted[1]], hosted[2], hosted[3]
    elif re.match(r"\w+:", target):
        return None
    else:
        file, _, anchor = target.partition("#")
        wanted = os.path.join(os.path.dirname(path), file) if file else path
    wanted = os.path.normpath(wanted).replace("\\", "/")
    if wanted.startswith("../"):
        return "outside the repository, link it on GitHub"
    if wanted not in known[repo]:
        return "no file"
    full = os.path.join(REPOS[repo], wanted)
    return "no heading" if anchor and full.endswith(".md") and anchor not in anchors(read(full)) else ""


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    checked = broken = 0
    listed = {repo: files(repo) for repo in REPOS}
    known = {repo: with_folders(paths) for repo, paths in listed.items()}
    for repo in REPOS:
        for path in (path for path in listed[repo] if path.endswith(".md")):
            text = read(os.path.join(REPOS[repo], path))
            # Blank out the examples, and keep the lines.
            text = re.sub(r"```.*?```|`[^`\n]*`", lambda m: re.sub(r"[^\n]", "x", m[0]), text, flags=re.S)
            for link in re.finditer(r"\]\(([^)\n]*)\)?", text):
                plain = re.fullmatch(r"\]\([^)\s<>]+\)", link[0])
                why = fault(repo, path, link[1], known) if plain else "not a plain target"
                checked += why is not None
                if why:
                    broken += 1
                    print("%s/%s:%d %s: %s" % (repo, path, text.count("\n", 0, link.start()) + 1, why, link[1]))
    print("%d links, %d broken" % (checked, broken))
    return 1 if broken or not checked else 0


if __name__ == "__main__":
    sys.exit(main())
