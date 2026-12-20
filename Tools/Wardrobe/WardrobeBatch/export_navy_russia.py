"""Export the saved Russian Navy set for Unity UMA."""

from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from author_navy_russia import FILES, OUTPUT
from export_navy_japan import main


if __name__ == '__main__':
    main(OUTPUT, FILES)
