# OpenCC dictionaries (Taiwan Traditional to Simplified)

Unchanged dictionary files from [OpenCC](https://github.com/BYVoid/OpenCC) release `ver.1.4.2`
(`data/dictionary/`), Apache License 2.0 (see `LICENSE`). They feed `opencc_tw2s.py`, a small pure-Python
reading of OpenCC's `tw2s.json` config, so the speech service converts Taiwan Traditional Chinese to
Simplified with OpenCC's own data and no pip install (aiml03 has no internet). If the `opencc` package is
installed, the service uses it instead.

| file | role in tw2s |
| --- | --- |
| `CJK_Compatibility_Ideographs.txt` | normalization |
| `TSPhrases.txt` | segmentation, and phrases of the second conversion step |
| `TWVariantsRevPhrases.txt` | first conversion step, phrases |
| `TWVariants.txt` | first conversion step: `TWVariantsRev` is this file with keys and values swapped (OpenCC's `reverse.py`) |
| `TSCharacters.txt` | second conversion step, characters (first value of each entry) |

OpenCC's generated `TSCharactersExt` (characters whose simplified form may show as tofu) is left out: the
service wants the common form, which `TSCharacters.txt` gives.

The folder is not called `opencc/` on purpose: beside `service.py` that name would shadow the `opencc` package.
