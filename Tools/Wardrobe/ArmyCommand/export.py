"""Export fitted officer patterns and packed cloth atlases from ArmyCommand.blend."""

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from PeriodSailors.export import export

export("ArmyCommand", "Command")
