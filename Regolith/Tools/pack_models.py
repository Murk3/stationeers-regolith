"""Convert the mod's Wavefront models to the packed form ItemArt.ReadObj loads without parsing text.

    python Tools/pack_models.py <folder>

Every .obj under the folder is rewritten in place, under the same name (the mod looks its models up by file name). Run on the
built mod (dist/Regolith/Art), never on Art/out: the text files are the sources. A file that is already packed is left alone.
The geometry is exactly what the text reader makes: x mirrored, polygons fanned, winding reversed, one vertex per distinct v/vt/vn.
"""
import array, os, struct, sys

MAGIC = b"RGLM1\0"

def pack(path):
    with open(path, "rb") as f:
        raw = f.read()
    if raw.startswith(MAGIC):
        return False
    pos, uv, nrm = [], [], []
    verts, uvs, norms, tris = array.array("f"), array.array("f"), array.array("f"), array.array("i")
    lookup = {}
    for line in raw.decode("utf-8-sig").splitlines():
        p = line.split()
        if not p:
            continue
        k = p[0]
        if k == "v":
            pos.append((-float(p[1]), float(p[2]), float(p[3])))
        elif k == "vt":
            uv.append((float(p[1]), float(p[2])))
        elif k == "vn":
            nrm.append((-float(p[1]), float(p[2]), float(p[3])))
        elif k == "f":
            idx = []
            for token in p[1:]:
                at = lookup.get(token)
                if at is None:
                    c = token.split("/")
                    at = lookup[token] = len(lookup)
                    verts.extend(pos[int(c[0]) - 1])
                    uvs.extend(uv[int(c[1]) - 1] if len(c) > 1 and c[1] else (0.0, 0.0))
                    norms.extend(nrm[int(c[2]) - 1] if len(c) > 2 and c[2] else (0.0, 1.0, 0.0))
                idx.append(at)
            for i in range(1, len(idx) - 1):
                tris.extend((idx[0], idx[i + 1], idx[i]))
    parts = [verts, uvs, norms, tris]
    if sys.byteorder == "big":
        for a in parts:
            a.byteswap()
    with open(path, "wb") as f:
        f.write(MAGIC + struct.pack("<ii", len(lookup), len(tris)))
        for a in parts:
            f.write(a.tobytes())
    return True

if __name__ == "__main__":
    if len(sys.argv) != 2 or not os.path.isdir(sys.argv[1]):
        sys.exit(__doc__)
    done = 0
    for root, _, files in os.walk(sys.argv[1]):
        for name in files:
            if name.lower().endswith(".obj"):
                path = os.path.join(root, name)
                try:
                    done += pack(path)
                except Exception as e:
                    sys.exit(f"{path}: {e}")
    print(f"{done} models packed")
