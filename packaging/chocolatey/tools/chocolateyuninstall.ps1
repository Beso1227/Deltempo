$ErrorActionPreference = 'Stop'

# Deltempo Chocolatey uninstall: shims are removed explicitly; the downloaded
# executables under tools\ are removed with the package directory. The
# portable build keeps no other machine state (settings/logs live under
# %LOCALAPPDATA%\Deltempo and are intentionally left for the user to delete).
Remove-BinFile -Name 'deltempo' -ErrorAction SilentlyContinue
Remove-BinFile -Name 'deltempo_cli' -ErrorAction SilentlyContinue
