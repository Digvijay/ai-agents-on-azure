"""Install the Azure CLI into its own virtual environment (about 750 MB).

Only the Azure lessons need it, so the dev container does not include it by default.

Usage: python scripts/install_azure_cli.py
"""

import os
import shutil
import subprocess
import sys
import venv
from pathlib import Path

if shutil.which("az"):
    raise SystemExit("The Azure CLI is already installed.")
if os.name != "posix":
    raise SystemExit("Outside the dev container, use the installer: https://learn.microsoft.com/cli/azure/install-azure-cli")

home = Path.home() / ".azure-cli-venv"
venv.create(home, with_pip=True)
subprocess.run([home / "bin" / "python", "-m", "pip", "install", "--quiet", "azure-cli"], check=True)
# /usr/local/bin, so that AzureCliCredential can find it from both Python and .NET.
link = ["ln", "-sf", str(home / "bin" / "az"), "/usr/local/bin/az"]
subprocess.run(link if os.geteuid() == 0 else ["sudo", *link], check=True)
print("Installed. Sign in with: az login --use-device-code", file=sys.stderr)
