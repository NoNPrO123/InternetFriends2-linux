#!/usr/bin/env python3
"""Extract a .NET single-file bundle (v6 format) without running it."""
import os
import struct
import sys
import zlib

EXE = sys.argv[1] if len(sys.argv) > 1 else "/home/eshmakov/Downloads/projectAlpha/InternetFriends2.exe"
OUT = sys.argv[2] if len(sys.argv) > 2 else "/home/eshmakov/Downloads/projectAlpha/extracted"

data = open(EXE, "rb").read()


def read_u7(p):
    value = 0
    shift = 0
    while True:
        b = data[p]
        p += 1
        value |= (b & 0x7F) << shift
        if not (b & 0x80):
            break
        shift += 7
    return value, p


def find_header():
    # Header: uint64 majorVersion (1..10), int32 fileCount (1..100000), bundle id string.
    for p in range(len(data) - 512, 0, -1):
        if p + 12 > len(data):
            continue
        major, count = struct.unpack_from("<Qi", data, p)
        if 1 <= major <= 10 and 1 <= count <= 100000:
            try:
                length = data[p + 12]
                if 4 <= length <= 64:
                    bid = data[p + 13 : p + 13 + length].decode("ascii")
                    if all(0x20 <= ord(c) < 0x7F for c in bid):
                        # also verify plausibility of deps/runtime config offsets
                        q = p + 13 + length
                        deps_off, deps_sz, rc_off, rc_sz, flags = struct.unpack_from("<qqqqQ", data, q)
                        if 0 < deps_off < len(data) and 0 < deps_sz < len(data):
                            return p, major, count
            except Exception:
                pass
    raise SystemExit("bundle header not found")


header_off, major, count = find_header()
print(f"Bundle header at {header_off}, version {major}, files {count}")

o = header_off + 8
count = struct.unpack_from("<i", data, o)[0]
o += 4
bid_len, o = read_u7(o)
bundle_id = data[o : o + bid_len].decode("utf-8")
o += bid_len
deps_off, deps_sz, rc_off, rc_sz, flags = struct.unpack_from("<qqqqQ", data, o)
o += 40
print(f"Bundle ID: {bundle_id}, flags: {flags}")

os.makedirs(OUT, exist_ok=True)
entries = []
for _ in range(count):
    off, size, csz = struct.unpack_from("<qqq", data, o)
    o += 24
    ftype = data[o]
    o += 1
    plen, o = read_u7(o)
    path = data[o : o + plen].decode("utf-8")
    o += plen
    entries.append((path, off, size, csz, ftype))

print(f"Parsed {len(entries)} entries, {len(data) - o} bytes after header table")

errors = 0
for path, off, size, csz, ftype in entries:
    raw = data[off : off + (csz if csz else size)]
    if csz:
        try:
            raw = zlib.decompress(raw, -15)
        except zlib.error:
            try:
                raw = zlib.decompress(raw)
            except Exception as e:
                errors += 1
                print(f"ERROR {path}: {e}")
                continue
    if len(raw) != size:
        print(f"WARN {path}: size {len(raw)} != expected {size}")
    dest = os.path.join(OUT, path)
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    with open(dest, "wb") as f:
        f.write(raw)

print(f"Done. Extracted to {OUT}, errors: {errors}")
