#!/bin/sh
# usage: editor.sh restart  -> closes the editor this script (or the dev loop) started, starts a hidden one, enters play mode
S=/d/SteamLibrary/steamapps/common/sbox
PIDFILE=/d/sbox-addons/tools/.editor.pid
cd /d/sbox-addons/sbox-q3mount/IdTech3
if [ -f $PIDFILE ]; then powershell -NoProfile -Command "Stop-Process -Id $(cat $PIDFILE) -Force -ErrorAction SilentlyContinue"; sleep 8; fi
powershell -NoProfile -Command "(Start-Process -PassThru -WorkingDirectory 'D:\SteamLibrary\steamapps\common\sbox' 'D:\SteamLibrary\steamapps\common\sbox\sbox-dev.exe' -ArgumentList '-project','D:\sbox-addons\sbox-q3mount\IdTech3\.sbproj','-nowindow').Id" | tr -d '\r' > $PIDFILE
for i in $(seq 1 60); do sleep 10; $S/bin/managed/sbox-cli --call editor_status >/dev/null 2>&1 && break; done
sleep 20
$S/bin/managed/sbox-cli --call play_start >/dev/null 2>&1
sleep 25
$S/bin/managed/sbox-cli --call editor_status | grep -E "IsPlaying|LastCompileErrors"
