import os
import sys

from unrpa import UnRPA

# Usage: python extract_rpa_cover.py <out_dir> <archive.rpa> [<archive.rpa> ...]
# Picks the best cover candidate across all archives, extracts only that file,
# and prints its full output path. Prints nothing if no image is found.
# Keep the ranking in sync with VnEngineService.FindCoverImage.

IMAGE_EXTS = {".png", ".jpg", ".jpeg", ".webp"}
PRIORITY = [
    "gui/main_menu",
    "images/main_menu",
    "images/bg/main_menu",
    "gui/title",
    "gui/game_menu",
]
KEYWORDS = ["main_menu", "cover", "splash", "title", "menu"]
UI_PARTS = ("gui/overlay/", "gui/button/", "gui/bar/", "gui/scrollbar/",
            "gui/slider/", "gui/phone/", "gui/window_icon")


def rank(path, length):
    p = path.replace(os.sep, "/").lower()
    stem, ext = os.path.splitext(p)
    if ext not in IMAGE_EXTS:
        return None
    if stem in PRIORITY:
        tier = PRIORITY.index(stem)
    elif any(part in p for part in UI_PARTS):
        tier = 300
    elif any(k in os.path.basename(stem) for k in KEYWORDS):
        tier = 100
    else:
        tier = 200
    # Within a tier, prefer the largest file (more likely a full-screen image)
    return tier, -length


def main(out_dir, archives):
    best = None  # (rank, archive, path, entry)
    for archive in archives:
        try:
            unrpa = UnRPA(archive)
            with open(archive, "rb") as f:
                index = unrpa.get_index(f)
        except Exception:
            continue

        for path, entry in index.items():
            _, length, _ = next(iter(entry))
            r = rank(path, length)
            if r is not None and (best is None or r < best[0]):
                best = (r, archive, path, entry)

    if best is None:
        return

    _, archive, path, entry = best
    unrpa = UnRPA(archive)
    version = unrpa.detect_version()
    out_path = os.path.join(out_dir, path)
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(archive, "rb") as f, open(out_path, "wb") as out:
        view = unrpa.extract_file(path, entry, 0, 1, f)
        version.postprocess(view, out)

    print(os.path.abspath(out_path))


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2:])
