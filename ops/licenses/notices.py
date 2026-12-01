# Prints THIRD_PARTY_NOTICES.md. Run by ops/licenses/notices.sh, after the restores it needs; see there.
#   python3 -I ops/licenses/notices.py <onnxruntime release zip>
# Reads only what the packages themselves carry: the .nuspec and license files in the NuGet cache, and package.json and
# the license files in web/node_modules. A license it doesn't know, with no file of its own, stops it.
import hashlib
import json
import pathlib
import re
import sys
import xml.etree.ElementTree as ET
import zipfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
HERE = ROOT / "ops" / "licenses"
NUGET = pathlib.Path.home() / ".nuget" / "packages"
# Not in the lock files, but in the Mac app: the self-contained server carries the runtime itself.
RUNTIME_PACKS = ["microsoft.netcore.app.runtime.osx-arm64", "microsoft.aspnetcore.app.runtime.osx-arm64"]
# Licenses whose text this file prints once, with each package's own copyright line beside its name.
KNOWN = {
    "MIT": "MIT License",
    "Apache-2.0": "Apache License 2.0",
    "Apache-2.0 OR MPL-2.0": "Apache License 2.0 (chosen from Apache-2.0 OR MPL-2.0)",
    "PostgreSQL": "PostgreSQL License",
}
MIT = """Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
"""


# The version in mac/Package.resolved; its LICENSE is in texts/, taken from the release's tag.
SPARKLE = "2.10.1"


def read_text(data):
    return data.decode("utf-8-sig", errors="replace").replace("\r\n", "\n").strip("\n") + "\n"


def fenced(text):
    longest = max((len(m) for m in re.findall(r"~+", text)), default=0)
    fence = "~" * max(4, longest + 1)
    return f"{fence}text\n{text}{fence}\n"


def cell(value):
    return " ".join(value.split()).replace("|", "\\|")


def locked_packages():
    found = set()
    for name in ["packages.lock.json", "packages.mac.lock.json"]:
        lock = json.loads((ROOT / "src" / "Ollo" / name).read_text())
        for section in lock["dependencies"].values():
            for package, entry in section.items():
                found.add((package.lower(), entry["resolved"]))
    for pack in RUNTIME_PACKS:
        versions = sorted(p.name for p in (NUGET / pack).iterdir())
        if len(versions) != 1:
            sys.exit(f"expected one version of {pack} in the NuGet cache, found {versions}")
        found.add((pack, versions[0]))
    return sorted(found)


def nuget_package(package, version):
    folder = NUGET / package / version
    nuspecs = list(folder.glob("*.nuspec"))
    if len(nuspecs) != 1:
        sys.exit(f"{package} {version} is not in the NuGet cache: run a locked restore first")
    meta = ET.parse(nuspecs[0]).getroot().find("{*}metadata")

    def field(tag):
        node = meta.find("{*}" + tag)
        return (node.text or "").strip() if node is not None else ""

    license_node = meta.find("{*}license")
    repo = meta.find("{*}repository")
    info = {
        "id": field("id"),
        "version": field("version"),
        "copyright": field("copyright") or ("Authors: " + field("authors") if field("authors") else ""),
        "url": field("projectUrl") or (repo.get("url", "") if repo is not None else ""),
        "license": "",
        "file": None,
    }
    if license_node is not None and license_node.get("type") == "expression":
        info["license"] = license_node.text.strip()
    elif license_node is not None and license_node.get("type") == "file":
        info["file"] = read_text((folder / license_node.text.strip()).read_bytes())
    for notices in ["THIRD-PARTY-NOTICES.TXT", "THIRD-PARTY-NOTICES.txt"]:
        if (folder / notices).exists():
            info["notices"] = read_text((folder / notices).read_bytes())
    if info["license"] and info["license"] not in KNOWN and info["file"] is None:
        sys.exit(f"{info['id']} {info['version']}: license {info['license']} has no text here; add it to notices.py")
    if not info["license"] and info["file"] is None:
        sys.exit(f"{info['id']} {info['version']}: no license in its .nuspec; look it up and add it to notices.py")
    return info


def npm_packages():
    lock = json.loads((ROOT / "web" / "package-lock.json").read_text())
    found = []
    for path, entry in sorted(lock["packages"].items()):
        if not path or entry.get("dev") or entry.get("devOptional"):
            continue
        folder = ROOT / "web" / path
        meta = json.loads((folder / "package.json").read_text())
        files = sorted(p for p in folder.iterdir() if re.match(r"(licen[cs]e|notice|copying)", p.name, re.I))
        if not files:
            sys.exit(f"{meta['name']} has no license file; add its text to notices.py")
        found.append({
            "id": meta["name"],
            "version": meta["version"],
            "license": str(meta.get("license", "")),
            "url": (meta.get("repository") or {}).get("url", "") if isinstance(meta.get("repository"), dict)
            else str(meta.get("repository", "")),
            "texts": [(p.name, read_text(p.read_bytes())) for p in files],
        })
    return found


def label(info):
    return KNOWN.get(info["license"], info["license"]) if info["license"] else "Its own license (text below)"


def print_nuget(packages, out):
    out.append("## The server (.NET packages)\n")
    out.append("In the Mac app (`Contents/Resources/server`) and the server image. Every package in "
               "`src/Ollo/packages.lock.json` and `packages.mac.lock.json`, and the .NET runtime packs the Mac "
               "app's self-contained server is published with. Build-time analyzers are listed too, though they "
               "don't ship.\n")
    out.append("| Package | Version | License | Copyright | Source |")
    out.append("|---|---|---|---|---|")
    for p in packages:
        out.append(f"| {cell(p['id'])} | {p['version']} | {cell(label(p))} | {cell(p['copyright'])} | "
                   f"{cell(p['url'])} |")
    out.append("")


def print_npm(packages, out):
    out.append("## The page (npm packages)\n")
    out.append("Built into the page the server serves (`wwwroot`): every production dependency in "
               "`web/package-lock.json`. Each one's license file is printed in full under License texts.\n")
    out.append("| Package | Version | License | Source |")
    out.append("|---|---|---|---|")
    for p in packages:
        out.append(f"| {cell(p['id'])} | {p['version']} | {cell(p['license'])} | {cell(p['url'])} |")
    out.append("")


def print_texts(nuget, npm, ort_zip, out):
    out.append("## License texts\n")
    out.append("### MIT License\n")
    out.append("For each package listed above under the MIT License, with the copyright line given for it there.\n")
    out.append(fenced(MIT))
    out.append("### Apache License 2.0\n")
    out.append("For each package listed above under the Apache License 2.0, and sherpa-onnx.\n")
    out.append(fenced(read_text((HERE / "texts" / "Apache-2.0.txt").read_bytes())))
    out.append(f"### Sparkle {SPARKLE}: its license file\n")
    out.append(fenced(read_text((HERE / "texts" / f"Sparkle-{SPARKLE}-LICENSE.txt").read_bytes())))
    out.append("### PostgreSQL License (Npgsql)\n")
    out.append(fenced(read_text((HERE / "texts" / "PostgreSQL-Npgsql.txt").read_bytes())))
    seen = {}
    for p in nuget:
        if p["file"] is not None:
            seen.setdefault(hashlib.sha256(p["file"].encode()).hexdigest(), (p["file"], []))[1].append(p["id"])
    for text, ids in seen.values():
        out.append(f"### {', '.join(ids)}: the license file it ships with\n")
        out.append(fenced(text))
    for p in npm:
        for name, text in p["texts"]:
            out.append(f"### {p['id']} {p['version']}: {name}\n")
            out.append(fenced(text))
    notices = {}
    for p in nuget:
        if "notices" in p:
            key = hashlib.sha256(p["notices"].encode()).hexdigest()
            notices.setdefault(key, (p["notices"], []))[1].append(f"{p['id']} {p['version']}")
    for text, ids in notices.values():
        out.append(f"### {', '.join(ids)}: THIRD-PARTY-NOTICES\n")
        out.append(fenced(text))
    with zipfile.ZipFile(ort_zip) as z:
        for name in sorted(z.namelist()):
            base = name.rsplit("/", 1)[-1]
            if base in ("LICENSE", "ThirdPartyNotices.txt"):
                out.append(f"### onnxruntime 1.28.2: {base}\n")
                out.append("`libonnxruntime.dylib` in the Mac app's server, from the sherpa-onnx package.\n")
                out.append(fenced(read_text(z.read(name))))


def print_mac(out):
    out.append("## The Mac app (Swift packages)\n")
    out.append("| Package | Version | License | Where |\n|---|---|---|---|")
    out.append(f"| Sparkle | {SPARKLE} | MIT (and the notices in its license file) | `Contents/Frameworks/Sparkle.framework`, the updater |\n")


def main():
    nuget = [nuget_package(package, version) for package, version in locked_packages()]
    npm = npm_packages()
    out = [read_text((HERE / "header.md").read_bytes())]
    print_nuget(nuget, out)
    print_npm(npm, out)
    print_mac(out)
    out.append(read_text((HERE / "not-bundled.md").read_bytes()))
    print_texts(nuget, npm, sys.argv[1], out)
    sys.stdout.write("\n".join(out).rstrip("\n") + "\n")


main()
