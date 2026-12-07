"""Record ICU Thai line breaks for the five playable character-creation descriptions."""

import argparse
import ctypes
import json
from pathlib import Path
import re
from zipfile import ZipFile

RACES = ("IMP", "POON", "KUBOLD", "BYRDLE", "CHANG")
SKILLS = ("SIPHON_LEECH", "LEG_UP", "ALACRITY", "INNER_FOCUS", "STURDY")
KEYS = [f"{prefix}_{value}_DESCRIPTION" for prefix, values in (("RACE", RACES), ("SKILL", SKILLS)) for value in values]


class LineBreaker:
    def __init__(self):
        self.icu = ctypes.CDLL("/usr/lib/libicucore.A.dylib")
        self.icu.ubrk_open.argtypes = (ctypes.c_int, ctypes.c_char_p, ctypes.POINTER(ctypes.c_uint16),
                                       ctypes.c_int32, ctypes.POINTER(ctypes.c_int32))
        self.icu.ubrk_open.restype = ctypes.c_void_p
        self.icu.ubrk_next.argtypes = (ctypes.c_void_p,)
        self.icu.ubrk_next.restype = ctypes.c_int32
        self.icu.ubrk_close.argtypes = (ctypes.c_void_p,)

    def text(self, value):
        encoded = value.encode("utf-16-le")
        length = len(encoded) // 2
        if length < 2:
            return value
        chars = (ctypes.c_uint16 * length).from_buffer_copy(encoded)
        status = ctypes.c_int32()
        iterator = self.icu.ubrk_open(2, b"th", chars, length, ctypes.byref(status))
        if not iterator or status.value > 0:
            raise RuntimeError(f"ICU line iterator failed: {status.value}")
        try:
            segments = []
            start = 0
            while (end := self.icu.ubrk_next(iterator)) >= 0:
                segment = encoded[2 * start:2 * end].decode("utf-16-le")
                segments.append(segment)
                if end < length and not segment[-1:].isspace() and not chr(chars[end]).isspace():
                    segments.append("\u200b")
                start = end
            return "".join(segments)
        finally:
            self.icu.ubrk_close(iterator)

    def rich_text(self, original):
        return "".join(part if index % 2 else self.text(part)
                       for index, part in enumerate(re.split(r"(<[^<>]+>)", original)))


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("package", type=Path)
    cli.add_argument("output", type=Path)
    args = cli.parse_args()
    with ZipFile(args.package) as archive:
        member = next(name for name in archive.namelist() if name.endswith("/strings.th-vnrevival.yml"))
        entries = {json.loads(k): json.loads(v) for k, v in (
            line.split(": ", 1) for line in archive.read(member).decode().splitlines()
        )}
    breaker = LineBreaker()
    rows = {key: {"source": entries[key], "withBreaks": breaker.rich_text(entries[key])} for key in KEYS}
    for key, row in rows.items():
        if row["withBreaks"].replace("\u200b", "") != row["source"]:
            raise ValueError(f"Unexpected text change in {key}")
    with args.output.open("x", encoding="utf-8") as output:
        json.dump(rows, output, ensure_ascii=False, indent=2)
        output.write("\n")
