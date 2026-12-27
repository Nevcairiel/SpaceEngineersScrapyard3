#!/usr/bin/env python3
"""Makes a checkout of the wiki equal to the pages in this repository.

    python tools/Publish-Wiki.py wiki <checkout of the wiki>

The GitHub Action .github/workflows/wiki.yml runs it, then commits and pushes. By itself it
only writes the .md files at the top of the checkout, and removes those that are no page any
more. It changes nothing if something is wrong: the exit code is then 1.

A published page differs from its file in two ways. The line with the title is gone, as the
wiki shows the file name as the title. And links to other pages have no .md, as the wiki
would open the plain text otherwise. tools/Check-Links.py checks where the links lead.
"""
import os
import re
import subprocess
import sys

# Runs of backticks of the same length. Code in a line can wrap, but not past an empty line.
CODE = re.compile(r"(?<!`)(`{3,})(?!`).*?(?<!`)\1(?!`)|(?<!`)(`{1,2})(?!`)(?:(?!\n\s*\n).)*?(?<!`)\2(?!`)", re.S)
LINK = re.compile(r"\]\(([^)\n]*)\)?")
# The sidebar and the footer have no title of their own.
UNTITLED = "_"


def read(path):
    with open(path, encoding="utf-8", newline="") as file:
        return file.read()


def published(name, text, names):
    """The page as the wiki needs it. Raises ValueError with what is wrong."""
    if not name.startswith(UNTITLED):
        title, _, text = text.partition("\n")
        if title != "# " + name.replace("-", " "):
            raise ValueError("the first line has to be the title '# %s'" % name.replace("-", " "))
        text = text.lstrip("\n")
    # Look at the links with all code blanked out, and change them in the text itself.
    plain = CODE.sub(lambda m: re.sub(r"[^\n]", "x", m[0]), text)
    parts, done = [], 0
    for link in LINK.finditer(plain):
        target = link[1]
        if re.match(r"https?://|#", target):
            continue
        page = re.fullmatch(r"([\w-]+)\.md(#[\w-]+)?", target)
        if not page or page[1] not in names or not link[0].endswith(")"):
            raise ValueError("can't convert the link '%s'" % target)
        parts += [text[done:link.start()], "](", page[1], page[2] or "", ")"]
        done = link.end()
    return "".join(parts) + text[done:]


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if len(sys.argv) != 3:
        print("Use: Publish-Wiki.py <folder of the pages> <checkout of the wiki>")
        return 1
    source, target = sys.argv[1:]
    if not os.path.isfile(os.path.join(source, "Home.md")):
        print("%s has no Home.md" % source)
        return 1
    # A wrong folder must not lose its documents.
    origin = subprocess.run(["git", "-C", target, "remote", "get-url", "origin"], capture_output=True, text=True)
    top = subprocess.run(["git", "-C", target, "rev-parse", "--show-prefix"], capture_output=True, text=True)
    if origin.returncode or not re.search(r"\.wiki(\.git)?/?$", origin.stdout.strip()) or top.stdout.strip():
        print("%s is no checkout of a wiki" % target)
        return 1

    names = [file[:-3] for file in sorted(os.listdir(source)) if file.endswith(".md")]
    pages, wrong = {}, False
    for name in names:
        try:
            pages[name + ".md"] = published(name, read(os.path.join(source, name + ".md")), names)
        except ValueError as error:
            print("%s.md: %s" % (name, error))
            wrong = True
    if wrong:
        return 1

    for file in sorted(os.listdir(target)):
        if file.endswith(".md") and file not in pages:
            os.remove(os.path.join(target, file))
            print("removed " + file)
    for file, text in pages.items():
        path = os.path.join(target, file)
        if not os.path.isfile(path) or read(path) != text:
            with open(path, "w", encoding="utf-8", newline="") as page:
                page.write(text)
            print("wrote " + file)
    print("%d pages" % len(pages))
    return 0


if __name__ == "__main__":
    sys.exit(main())
