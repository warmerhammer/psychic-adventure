import pickle
import struct
import zlib
import json
import sys


def walk_nodes(nodes):
    for node in nodes:
        yield node
        if hasattr(node, 'block'):
            yield from walk_nodes(node.block)
        if hasattr(node, 'entries'):
            for _, block in node.entries:
                yield from walk_nodes(block)


def parse_rpyc(path):
    with open(path, "rb") as f:
        data = f.read()

    if data[:10] == b"RENPY RPC2":
        # Parse slot table
        pos = 10
        slots = {}
        while True:
            slot, start, length = struct.unpack("<III", data[pos:pos + 12])
            pos += 12
            if slot == 0:
                break
            slots[slot] = (start, length)
        start, length = slots[1]
        raw = data[start:start + length]
    else:
        # Legacy RPYC v1: zlib directly after a 0-byte/older header
        raw = data

    ast = pickle.loads(zlib.decompress(raw))
    pages = []
    current = None

    for node in walk_nodes(ast.nodes):
        node_type = type(node).__name__

        if node_type == "Scene":
            current = {
                "background": node.imspec[0] if node.imspec else None,
                "sprites": [],
                "dialogue": []
            }
            pages.append(current)

        elif node_type == "Show" and current is not None:
            current["sprites"].append(" ".join(node.imspec))

        elif node_type == "Say" and current is not None:
            current["dialogue"].append({
                "who": node.who,
                "what": node.what
            })

    print(json.dumps(pages))


if __name__ == "__main__":
    argOne = "D:/Games/Forbidden Thoughts ch.2 up.2 PC/ForbiddenThoughtsChapter2-update2-pc/game/autosave.rpy"
    parse_rpyc(argOne)
