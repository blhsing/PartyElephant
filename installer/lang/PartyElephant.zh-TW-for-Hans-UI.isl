; Loaded last by the "zhtwhans" [Languages] entry: the same Traditional Chinese text, but registered as
; LanguageID $0804 so that Windows with a Simplified Chinese display language (zh-CN, zh-SG) also gets zh-TW.
; Without it Inno Setup skips Traditional Chinese for Simplified-Chinese UIs and would fall back to English, while
; the project rule (docs/ARCHITECTURE.md) is: any Chinese variant -> zh-TW.
[LangOptions]
LanguageID=$0804
