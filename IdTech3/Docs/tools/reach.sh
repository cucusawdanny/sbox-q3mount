#!/bin/sh
# usage: [NAVMESH=true] reach.sh <map>...   (editor open and in play mode)
for m in "$@"; do
  sed -e "s#^var map = \"[^\"]*\"#var map = \"$m\"#" -e "s#^var useNavMesh = false#var useNavMesh = ${NAVMESH:-false}#" D:/sbox-addons/tools/nav_reach.cs > D:/sbox-addons/tools/.reach_run.cs
  D:/SteamLibrary/steamapps/common/sbox/bin/managed/sbox-cli --call run_csharp '{"path":"D:/sbox-addons/tools/.reach_run.cs"}' | tr -d '\r\n' | sed 's/   */ /g'
  echo
done
