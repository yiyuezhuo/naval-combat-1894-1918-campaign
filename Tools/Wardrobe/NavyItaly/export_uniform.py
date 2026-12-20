from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'Jellicoe'))
from export import export_outfit
export_outfit('NavyItaly',('ServiceCoat','PeakedCap','ServiceTrousers'))
