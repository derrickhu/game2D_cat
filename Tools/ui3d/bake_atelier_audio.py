"""Compatibility entry for the shared wardrobe sound bank."""
from pathlib import Path
import sys

if __name__ == '__main__':
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'audio'))
    from bake import OUT, render, score
    render(OUT, [name for name, *_ in score() if name.startswith("atelier_")]
           + ["atelier_sew", "atelier_reveal"])
