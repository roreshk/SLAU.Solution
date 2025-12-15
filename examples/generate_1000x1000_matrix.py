#!/usr/bin/env python3
"""
Utility script that generates a 1000x1000 diagonally dominant matrix together
with the corresponding free-term column. Files are written into the current
examples directory so they can be loaded straight from the client UI.
"""

from __future__ import annotations

from pathlib import Path

SIZE = 1000
EXAMPLES_DIR = Path(__file__).parent
MATRIX_PATH = EXAMPLES_DIR / "matrix_1000x1000.txt"
FREETERMS_PATH = EXAMPLES_DIR / "freeterms_1000.txt"
NODES_PATH = EXAMPLES_DIR / "nodes_localhost.txt"


def generate_matrix() -> None:
    """Creates a banded diagonally-dominant matrix."""
    diag_base = 2000
    with MATRIX_PATH.open("w", encoding="utf-8") as matrix_file:
        for i in range(SIZE):
            row_values: list[str] = []
            for j in range(SIZE):
                if i == j:
                    value = diag_base + (i % 11)
                elif abs(i - j) == 1:
                    value = -5
                elif abs(i - j) == 2:
                    value = 2
                else:
                    value = 0
                row_values.append(str(value))
            matrix_file.write(" ".join(row_values))
            if i < SIZE - 1:
                matrix_file.write("\n")


def generate_free_terms() -> None:
    """Creates a deterministic column of free terms."""
    with FREETERMS_PATH.open("w", encoding="utf-8") as freeterm_file:
        for i in range(SIZE):
            value = (i % 17) - 8  # values from -8 to 8
            freeterm_file.write(f"{value}\n")


def ensure_nodes_example() -> None:
    """Keeps a small helper file with default localhost workers."""
    if NODES_PATH.exists():
        return

    with NODES_PATH.open("w", encoding="utf-8") as nodes_file:
        for offset in range(6):
            port = 6001 + offset
            nodes_file.write(f"localhost:{port}\n")


def main() -> None:
    EXAMPLES_DIR.mkdir(parents=True, exist_ok=True)
    print(f"Generating {SIZE}x{SIZE} matrix at {MATRIX_PATH} ...")
    generate_matrix()
    print(f"Free terms saved to {FREETERMS_PATH}")
    generate_free_terms()
    ensure_nodes_example()
    print("Done. Files are ready for import via the client UI.")


if __name__ == "__main__":
    main()

