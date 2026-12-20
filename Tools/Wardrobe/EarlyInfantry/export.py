"""Export only new patterns. Imported Infantry patterns are shared references."""

from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from PeriodSailors.export import export

export("EarlyInfantry", "Early", ["HuaiShoes"])
