# -*- coding: utf-8 -*-
"""Taiwan Traditional -> Simplified Chinese with OpenCC's own dictionaries, in pure Python (no pip install).

Follows OpenCC's tw2s.json (ver.1.4.2): normalize CJK compatibility ideographs, segment by longest match on TSPhrases,
then in each segment (a phrase, or a run of unmatched characters) two conversion steps, each a longest match over a group of dictionaries with OpenCC's
short-circuit policy (the first dictionary in the group that matches at a position wins, with its longest key):
  1. TWVariantsRevPhrases, TWVariantsRev (TWVariants with keys and values swapped)
  2. TSPhrases, TSCharacters
Every entry maps to its first value, as OpenCC does. The dictionaries are in opencc_dicts/ beside this file (see its README).
"""
import os

HERE = os.path.dirname(os.path.abspath(__file__))


def _read(path):
    """OpenCC text dictionary: 'key<TAB>value value ...' lines; '#' comments. Returns {key: [values]}."""
    out = {}
    with open(path, encoding="utf-8") as f:
        for line in f:
            line = line.rstrip("\r\n")
            if not line or line.startswith("#") or "\t" not in line:
                continue
            key, values = line.split("\t", 1)
            vals = values.split(" ")
            if key and vals and vals[0]:
                out.setdefault(key, vals)
    return out


class _Dict:
    def __init__(self, entries):
        self.map = entries
        self.max_len = max((len(k) for k in entries), default=0)

    def match(self, text, i):
        """Longest key starting at text[i]: (key length, value) or None."""
        for n in range(min(self.max_len, len(text) - i), 0, -1):
            v = self.map.get(text[i:i + n])
            if v is not None:
                return n, v
        return None


def _first(d):
    return _Dict({k: v[0] for k, v in d.items()})


def _reverse(d):
    """OpenCC's reverse.py: every value maps back to its key (keys joined in file order when several share a value)."""
    out = {}
    for k, vals in d.items():
        for v in vals:
            out.setdefault(v, []).append(k)
    return _Dict({k: v[0] for k, v in out.items()})


def _convert_group(group, text):
    out, i = [], 0
    while i < len(text):
        for d in group:
            m = d.match(text, i)
            if m:
                out.append(m[1])
                i += m[0]
                break
        else:
            out.append(text[i])
            i += 1
    return "".join(out)


class Tw2s:
    def __init__(self, folder=None):
        folder = folder or os.environ.get("PE_OPENCC_DIR") or os.path.join(HERE, "opencc_dicts")
        p = lambda name: os.path.join(folder, name)  # noqa: E731
        norm = _read(p("CJK_Compatibility_Ideographs.txt"))
        self._norm = str.maketrans({k: v[0] for k, v in norm.items() if len(k) == 1})
        ts_phrases = _first(_read(p("TSPhrases.txt")))
        self._seg = ts_phrases
        self._chain = [
            [_first(_read(p("TWVariantsRevPhrases.txt"))), _reverse(_read(p("TWVariants.txt")))],
            [ts_phrases, _first(_read(p("TSCharacters.txt")))],
        ]

    def _segments(self, text):
        """OpenCC's max-match segmentation: a TSPhrases key is a segment of its own; unmatched characters stay together."""
        i, start = 0, 0
        while i < len(text):
            m = self._seg.match(text, i)
            if m:
                if start < i:
                    yield text[start:i]
                yield text[i:i + m[0]]
                i += m[0]
                start = i
            else:
                i += 1
        if start < len(text):
            yield text[start:]

    def convert(self, text):
        if not text:
            return text
        text = text.translate(self._norm)
        out = []
        for seg in self._segments(text):
            for group in self._chain:
                seg = _convert_group(group, seg)
            out.append(seg)
        return "".join(out)


if __name__ == "__main__":
    import sys
    conv = Tw2s()
    for arg in sys.argv[1:] or [sys.stdin.read()]:
        print(conv.convert(arg))
