import sys
from pathlib import Path

from unrpa import UnRPA


def extract(archive: str, out_dir: str = "extracted") -> None:
    Path(out_dir).mkdir(parents=True, exist_ok=True)
    # mkdir=True  -> recreate the archive's internal folder structure (the -m flag)
    # path=out_dir -> output directory (the -p flag)
    UnRPA(archive, mkdir=True, path=out_dir).extract_files()
    print(f"Extracted '{archive}' -> '{out_dir}'")


if __name__ == "__main__":
    archive = sys.argv[1] if len(sys.argv) > 1 else "audio.rpa"
    out_dir = sys.argv[2] if len(sys.argv) > 2 else "extracted"
    extract(archive, out_dir)