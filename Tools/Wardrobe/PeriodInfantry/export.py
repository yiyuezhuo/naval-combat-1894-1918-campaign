"""Export the edited infantry patterns using the shared neutral UMA binding."""

from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from PeriodSailors.export import export

export("PeriodInfantry", "Infantry", ["Boots"])
