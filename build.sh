#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
GAME_DIR="$SCRIPT_DIR/../SUPERHOT"
MANAGED_DIR="$GAME_DIR/SH_Data/Managed"
MELON_DIR="$GAME_DIR/MelonLoader/net35"
OUT_DLL="$GAME_DIR/Mods/SuperhotCrouch.dll"

CSC_DLL="$(find /usr/share/dotnet/sdk -name csc.dll | sort -V | tail -n 1)"
mkdir -p "$GAME_DIR/Mods"

dotnet "$CSC_DLL" \
  -target:library \
  -optimize+ \
  -nostdlib \
  -noconfig \
  -langversion:latest \
  -out:"$OUT_DLL" \
  -r:"$MANAGED_DIR/mscorlib.dll" \
  -r:"$MANAGED_DIR/System.dll" \
  -r:"$MANAGED_DIR/System.Core.dll" \
  -r:"$MANAGED_DIR/Assembly-CSharp.dll" \
  -r:"$MANAGED_DIR/UnityEngine.dll" \
  -r:"$MANAGED_DIR/UnityEngine.CoreModule.dll" \
  -r:"$MANAGED_DIR/UnityEngine.PhysicsModule.dll" \
  -r:"$MANAGED_DIR/UnityEngine.InputLegacyModule.dll" \
  -r:"$MELON_DIR/MelonLoader.dll" \
  -r:"$MELON_DIR/0Harmony.dll" \
  "$SCRIPT_DIR/CrouchMod.cs"

echo "Built $OUT_DLL"
