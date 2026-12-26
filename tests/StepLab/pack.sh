#!/bin/bash
# pack.sh [old tag's commit] : the packages of this commit, of StepLab and (optional) of an older commit, into $KILN_OUT/pk
set -e
o=${KILN_OUT:?}/pk; rm -rf "$o"; mkdir -p "$o"
dotnet build -c Release -t:KilnPack "-p:KilnPackageOutputPath=$o/new/" -v:q -nologo MoreFlameAltars.csproj
(cd tests/StepLab && dotnet build -c Release -t:KilnPack "-p:KilnPackageOutputPath=$o/lab/" -v:q -nologo StepLab.csproj)
if [ -n "${1:-}" ]; then
  rm -rf "$KILN_OUT/old"; git worktree add --force --detach "$KILN_OUT/old" "$1"
  (cd "$KILN_OUT/old" && dotnet build -c Release -t:KilnPack "-p:KilnPackageOutputPath=$o/old/" -v:q -nologo MoreFlameAltars.csproj)
  git worktree remove --force "$KILN_OUT/old"
fi
find "$o" -name '*.kiln' | xargs ls -l
