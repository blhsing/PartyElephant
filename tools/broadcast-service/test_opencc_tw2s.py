# -*- coding: utf-8 -*-
"""Golden cases for opencc_tw2s.py (outputs of the OpenCC 1.4.2 library, config tw2s). Standard library only:
python test_opencc_tw2s.py"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from opencc_tw2s import Tw2s  # noqa: E402

CASES = {
    "乾淨的頭髮": "干净的头发",
    "乾隆皇帝後來發現": "乾隆皇帝后来发现",
    "裡面的麵包和著名的瞭解": "里面的面包和著名的了解",
    "他喫了一個雞蛋，鍾先生的鐘": "他吃了一个鸡蛋，钟先生的钟",
    "等著吧，他待著不走": "等着吧，他待着不走",
    "各位觀眾晚安，歡迎收看叮噹派對！": "各位观众晚安，欢迎收看叮当派对！",
    "這隻台灣黑熊的週末": "这只台湾黑熊的周末",
    "Jingle Rally 第3圈": "Jingle Rally 第3圈",
    "": "",
}


class Tw2sTest(unittest.TestCase):
    def test_golden(self):
        conv = Tw2s()
        for src, want in CASES.items():
            self.assertEqual(conv.convert(src), want, src)


if __name__ == "__main__":
    unittest.main()
