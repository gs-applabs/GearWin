# Compatibility entry point; deterministic generator is make_wizard_images.mjs.
from pathlib import Path
import subprocess
subprocess.run(["node", str(Path(__file__).with_name("make_wizard_images.mjs"))], check=True)
