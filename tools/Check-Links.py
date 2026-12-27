#!/usr/bin/env python3
"""Checks every link between the documents of this repository and of SY-Content, headings too.

    python tools/Check-Links.py

Takes the .md files that git tracks or would add. A link that leads nowhere is printed with
its file and line, and the exit code is then 1. A target has to be in git and written in the
same case, as GitHub asks for both. Links to other websites are not followed, but
those to a file of the two repositories on GitHub are looked up in the working copies.
SY-Content is expected next to this repository.

The pages in the folder wiki have rules of their own, as the wiki shows them without this
repository around them: they link only to each other, each one starts with its file name as
its title, and the sidebar has them all. tools/Publish-Wiki.py publishes them.
"""
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REPOS = {"SY": ROOT, "SY-Content": os.path.join(os.path.dirname(ROOT), "SY-Content")}
# Their names on GitHub.
HOSTED = {"SpaceEngineersScrapyard3": "SY", "SpaceEngineersScrapyard3Conversion": "SY-Content"}
WIKI = "wiki/"
SIDEBAR = WIKI + "_Sidebar.md"
# The wiki shows these around every page. They have no title and aren't in the sidebar.
AROUND = (SIDEBAR, WIKI + "_Footer.md")
# The only links tools/Publish-Wiki.py takes.
WIKI_LINK = r"https?://.*|#[\w-]+|[\w-]+\.md(#[\w-]+)?"
# Runs of backticks of the same length. Code in a line can wrap, but not past an empty line.
CODE = re.compile(r"(?<!`)(`{3,})(?!`).*?(?<!`)\1(?!`)|(?<!`)(`{1,2})(?!`)(?:(?!\n\s*\n).)*?(?<!`)\2(?!`)", re.S)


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


def without_code(text):
    """Blanks out the examples, and keeps the lines."""
    return CODE.sub(lambda m: re.sub(r"[^\n]", "x", m[0]), text)


def anchor_of(heading):
    name = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", heading.strip()).lower()
    return re.sub(r"[^\w\- ]", "", name).replace(" ", "-")


def anchors(text):
    """The anchors GitHub makes for the headings. The second of the same name gets -1."""
    found, count, fence = set(), {}, False
    for line in text.split("\n"):
        if line.strip().startswith("```"):
            fence = not fence
        heading = None if fence else re.match(r"#{1,6} (.*)", line)
        if heading:
            name = anchor_of(heading[1])
            number = count.get(name, 0)
            count[name] = number + 1
            found.add("%s-%d" % (name, number) if number else name)
    return found


def title(path):
    """What the wiki shows as the title of a page: its file name."""
    return path[len(WIKI):-3].replace("-", " ")


def page_faults(pages):
    """What is wrong with the pages of the wiki besides their links, as path, line and fault."""
    listed, sidebar = {}, read(os.path.join(ROOT, SIDEBAR))
    for path in pages:
        same = listed.setdefault(path.lower(), path)
        if same != path:
            yield path, 1, "differs from %s only in case" % same
        if "/" in path[len(WIKI):]:
            yield path, 1, "in a subfolder, the wiki has none"
        text = read(os.path.join(ROOT, path))
        plain = without_code(text)
        for found in re.finditer(r"\[\[", plain):
            yield path, plain.count("\n", 0, found.start()) + 1, "[[ makes a link of its own in the wiki"
        if path in AROUND:
            continue
        if text.split("\n")[0] != "# " + title(path):
            yield path, 1, "the first line isn't the title '# %s'" % title(path)
        if anchor_of(title(path)) + "-1" in anchors(text):
            yield path, 1, "a heading is the same as the title"
        if "](%s)" % path[len(WIKI):] not in sidebar:
            yield path, 1, "not in the sidebar"


def fault(repo, path, target, known):
    """Why the link leads nowhere, "" if it doesn't, None if it isn't one to check."""
    if repo == "SY" and path.startswith(WIKI) and not re.fullmatch(WIKI_LINK, target):
        return "outside the wiki, or not written as page.md#heading"
    source, hosted = repo, re.match(r"https://github\.com/[^/]+/([^/]+)/blob/master/([^#]*)#?(.*)", target)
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
    to_wiki = wanted.startswith(WIKI) and repo == "SY"
    if source == "SY" and path.startswith(WIKI) and hosted:
        return "write the name of the page only"
    if to_wiki and anchor and anchor == anchor_of(title(wanted)):
        return "the title has no heading in the wiki, link the page"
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
            text = without_code(text)
            for link in re.finditer(r"\]\(([^)\n]*)\)?", text):
                plain = re.fullmatch(r"\]\([^)\s<>]+\)", link[0])
                why = fault(repo, path, link[1], known) if plain else "not a plain target"
                checked += why is not None
                if why:
                    broken += 1
                    print("%s/%s:%d %s: %s" % (repo, path, text.count("\n", 0, link.start()) + 1, why, link[1]))
    for path, line, why in page_faults([p for p in listed["SY"] if p.startswith(WIKI) and p.endswith(".md")]):
        broken += 1
        print("SY/%s:%d %s" % (path, line, why))
    print("%d links, %d broken" % (checked, broken))
    return 1 if broken or not checked else 0


if __name__ == "__main__":
    sys.exit(main())
