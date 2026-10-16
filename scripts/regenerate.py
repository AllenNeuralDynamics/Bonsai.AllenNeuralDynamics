# /// script
# requires-python = ">=3.11"
# dependencies = [
#     "aind-behavior-services @ git+https://github.com/AllenNeuralDynamics/Aind.Behavior.Services@sgen",
# ]
# ///
"""Regenerates the C# types of the packages generated from Aind.Behavior.Services.

Run from anywhere with `uv run scripts/regenerate.py [project ...]`; with no projects,
all are regenerated. The upstream revision is pinned in regenerate.py.lock; update it
with `uv lock --script scripts/regenerate.py --upgrade-package aind-behavior-services`.
bonsai-sgen comes from Aind.Behavior.Services, and must match the minor release of the
Bonsai.Sgen tool in .config/dotnet-tools.json.
"""

import argparse
import os
import subprocess
from pathlib import Path

from bonsai.sgen.cli import main as sgen

ROOT = Path(__file__).resolve().parent.parent

# Each project gets the C# types of every namespace declared by its modules.
PROJECTS = {
    "AllenNeuralDynamics.AindBehaviorServices": [
        "aind_behavior_services.data_types",
    ],
    "AllenNeuralDynamics.AindBehaviorServices.MessageProtocol": [
        "aind_behavior_services.message_protocol",
    ],
    "AllenNeuralDynamics.AindManipulator": [
        "aind_behavior_services.rig.aind_manipulator",
    ],
}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("projects", nargs="*", metavar="project", help=f"One of: {', '.join(PROJECTS)}.")
    projects = parser.parse_args().projects or list(PROJECTS)
    unknown = set(projects) - set(PROJECTS)
    if unknown:
        parser.error(f"unknown projects: {', '.join(sorted(unknown))}")

    os.chdir(ROOT)
    subprocess.run(["dotnet", "tool", "restore"], check=True)
    for project in projects:
        output = ROOT / "src" / project
        for stale in output.glob("*.Generated.cs"):
            stale.unlink()
        code = sgen(["generate", *PROJECTS[project], "-o", str(output), "--serializer", "json"])
        if code != 0:
            return code
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
