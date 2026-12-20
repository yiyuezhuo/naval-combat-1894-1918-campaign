"""Export the edited Chinese Navy outfit to UMA wardrobe slot files."""

from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_navy_china import OUTPUT
from export_navy_japan import main


if __name__ == '__main__':
    main(OUTPUT)
