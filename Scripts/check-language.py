#!/usr/bin/env python3
"""Prüft, dass jeder sichtbare Text beider Apps in beiden Sprachen im Code steht: L("English", "Deutsch") oder P(…).

Meldet deutsche Wörter außerhalb eines Paars, deutsche Wörter in der englischen Hälfte und Paare mit ungleichen Einsetzungen.
Aufruf vom Projektordner aus: python3 Scripts/check-language.py
"""
import glob, os, re, sys

# Deutsche Bezeichner, die nie jemand sieht: Schlüssel in Einstellungen, Kennungen, Startoptionen und Dateinamen.
INTERNAL = set(filter(None, map(str.strip, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "internal-names.txt"), encoding="utf-8").read().split("\n"))))


def literals(src, cs):
    out=[]; n=len(src)
    def code(i, stop):                      # liest Code bis zur schließenden Klammer
        depth=0
        while i<n:
            c=src[i]
            if src.startswith('//',i):
                i=src.find('\n',i); i=n if i<0 else i; continue
            if src.startswith('/*',i): i=src.index('*/',i)+2; continue
            if cs and c=="'" :
                j=i+1
                while src[j]!="'": j+= 2 if src[j]=='\\' else 1
                i=j+1; continue
            if not cs and c=='#' and src[i+1:i+2] in '"#':
                h=0
                while src[i+h]=='#': h+=1
                if src[i+h]=='"':
                    e=src.index('"'+'#'*h, i+h+1); i=e+1+h; continue
            if c=='"' or (cs and (src.startswith('$"',i) or src.startswith('@"',i) or src.startswith('$@"',i) or src.startswith('@$"',i))):
                i=string(i); continue
            if stop and c in '([{': depth+=1
            if stop and c in ')]}':
                if depth==0 and c==stop: return i
                depth-=1
            i+=1
        return i
    def string(i):
        s=i; inter=verb=False
        while src[i]!='"':
            inter|=src[i]=='$'; verb|=src[i]=='@'; i+=1
        if src.startswith('"""',i):
            i+=3
            while not src.startswith('"""',i):
                if not cs and src.startswith('\\(',i): i=code(i+2,')')+1
                else: i+= 2 if src[i]=='\\' and not cs else 1
            out.append((s,i+3)); return i+3
        i+=1
        while src[i]!='"' or (verb and src.startswith('""',i)):
            if verb and src.startswith('""',i): i+=2; continue
            if not cs and src.startswith('\\(',i): i=code(i+2,')')+1; continue
            if cs and inter and src[i]=='{':
                if src[i+1]=='{': i+=2; continue
                i=code(i+1,'}')+1; continue
            i+= 2 if src[i]=='\\' and not verb else 1
        out.append((s,i+1)); return i+1
    code(0, None)
    return sorted(out)


def plain(literal, cs):
    """Der Text ohne Einsetzungen, dazu die Zahl der Einsetzungen."""
    body, count, out, i = literal, 0, "", 0
    while i < len(body):
        if (not cs and body.startswith("\\(", i)) or (cs and literal.startswith("$") and body[i] == "{" and body[i + 1] != "{"):
            depth, i, count = 1, i + (1 if cs else 2), count + 1
            while depth:
                depth += {"(": 1, "{": 1, ")": -1, "}": -1}.get(body[i], 0)
                i += 1
            out += " "
            continue
        out += body[i]; i += 1
    return out, count


def words(text): return {w.lower() for w in re.findall(r"[A-Za-zÄÖÜäöüß]{2,}", re.sub(r"\\[nrt]", " ", text))}


pairs, singles = [], []
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
for path in sorted(glob.glob(root + "/Mac/Sources/*/*.swift") + glob.glob(root + "/Windows/App/*.cs") + glob.glob(root + "/Windows/Core/**/*.cs", recursive=True)):
    cs, src = path.endswith(".cs"), open(path, encoding="utf-8").read()
    if "/obj/" in path or "/bin/" in path or "LightShader" in path: continue
    found, name = literals(src, cs), os.path.relpath(path, root)
    halves = {}
    for a, b in found:
        if re.search(r"\b[LP]\($|\bnew Phrase\($", src[max(0, a - 12):a]):
            second = next((x for x in found if x[0] >= b), None)
            if second and re.fullmatch(r",\s*", src[b:second[0]]):
                halves[a], halves[second[0]] = "en", "de"
                pairs.append((name, src.count("\n", 0, a) + 1, plain(src[a:b], cs), plain(src[second[0]:second[1]], cs)))
    singles += [(name, src.count("\n", 0, a) + 1, src[a:b], plain(src[a:b], cs)[0]) for a, b in found if a not in halves]

english, german = set(), set()
for _, _, en, de in pairs: english |= words(en[0]); german |= words(de[0])
only = german - english
problems = []
for name, line, en, de in pairs:
    if words(en[0]) & only or re.search("[äöüßÄÖÜ„]", en[0]): problems.append(f"{name}:{line}: Deutsch in der englischen Hälfte: {en[0]}")
    if en[1] != de[1]: problems.append(f"{name}:{line}: Einsetzungen {en[1]} gegen {de[1]}: {en[0]}")
for name, line, literal, text in singles:
    if literal[1:-1] in INTERNAL or literal.lstrip("$@")[1:-1] in INTERNAL: continue
    if words(text) & only or re.search("[äöüßÄÖÜ„]", text): problems.append(f"{name}:{line}: ohne englische Fassung: {literal}")
if "--pairs" in sys.argv: print("\n".join(f"{n}:{l}\t{e[0]}\t{d[0]}" for n, l, e, d in pairs))
print("\n".join(problems) or f"✓ {len(pairs)} Texte, alle in beiden Sprachen")
sys.exit(1 if problems else 0)
