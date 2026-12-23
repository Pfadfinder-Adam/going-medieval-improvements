#!/bin/sh
# Build GmTweaks.dll with Roslyn csc against the game's own Mono libs and BepInEx 5 (uses a response file: paths have spaces).
M="${GM_MANAGED:-<Going Medieval>/Going Medieval_Data/Managed}"
B="${BEPINEX_CORE:-<BepInEx 5.4.23>/BepInEx/core}"
CSC="${CSC:-csc}"
cd "$(dirname "$0")"
mkdir -p out
{
  echo "-nologo -nostdlib -noconfig -target:library -optimize -langversion:9 -out:out/GmTweaks.dll"
  for r in mscorlib netstandard System System.Core Assembly-CSharp UnityEngine UnityEngine.CoreModule UnityEngine.UI UnityEngine.UIModule UnityEngine.InputLegacyModule UnityEngine.PhysicsModule Unity.TextMeshPro; do echo "-r:\"$M/$r.dll\""; done
  echo "-r:\"$B/BepInEx.dll\""
  echo "-r:\"$B/0Harmony.dll\""
  echo "-r:\"$M/UnityEngine.TextRenderingModule.dll\""
  echo "-r:\"$M/UnityEngine.ImageConversionModule.dll\""
  echo "-resource:res/stability_six.png,stability_six.png"
  echo "src/GmTweaks.cs src/Ui.cs src/Traits.cs src/GoalTrace.cs src/FastAi.cs src/PetHaul.cs src/PetHaulCheckbox.cs src/MaterialWarmth.cs src/BattleKit.cs src/CapRow.cs src/FastPaths.cs src/MaterialSort.cs src/PathHelpers.cs src/PrayThreshold.cs src/HourLength.cs src/FreezeWatch.cs src/FrameProfile.cs src/StabilityDigits.cs src/RoofSize.cs src/HoldGround.cs src/Formation.cs"
} > out/build.rsp
"$CSC" @out/build.rsp
