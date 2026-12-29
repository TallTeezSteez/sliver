#!/bin/bash
# Tests Sliver in a simulated Windows with stand-in apps, on three pretend monitors.
# Needs: python3, wine and wine-mono, mono-mcs, xvfb, openbox, xdotool, imagemagick.
# WINEPREFIX must be a prefix with wine-mono in it. Takes about 2 minutes.
here=$(cd "$(dirname "$0")" && pwd); repo=$(cd "$here/../.." && pwd)
export WINEPREFIX=${WINEPREFIX:-$HOME/.wine-sliver}
D=:${SIM_DISPLAY:-79}; T=$WINEPREFIX/drive_c/t; bad=0; port=${SIM_PORT:-8099}
W(){ env -i HOME="$HOME" USER=root PATH=/usr/bin:/bin DISPLAY=$D WINEPREFIX="$WINEPREFIX" WINEDEBUG=-all WINEDLLOVERRIDES="winemenubuilder.exe=d" LANG=C.UTF-8 \
     MONS='0,700,1000,700,0;1000,700,1600,800,1;1200,0,1200,700,0' FAKES='C:\t' OBSDIR='C:\t' SLIVER_SITE="http://127.0.0.1:$port" "$@"; }   # left; main; top
X(){ DISPLAY=$D xdotool "$@"; }
G(){ (W wine "$@" >/dev/null 2>&1 &); }
key(){ W wine "C:\\t\\sl\\Layouts\\$1.exe" >/dev/null 2>&1; sleep 4; }
drag(){ X mousemove $1 $2; sleep .2; X mousedown 1; sleep .15; for i in 1 2 3 4 5 6 7 8; do X mousemove $(($1+($3-$1)*i/8)) $(($2+($4-$2)*i/8)); sleep .05; done; sleep .5; X mouseup 1; sleep 1.7; }
is(){ local got i; for i in 1 2 3 4 5; do got=$(cut -d' ' -f2,3 "$T/$2.txt" 2>/dev/null); [ -n "$got" ] && break; sleep .1; done; if [ "$got" = "$3" ]; then echo "ok    $1"; else echo "WRONG $1: $2 is at '$got', should be '$3'"; for a in "t3 code" claude chatgpt brave discord obs64; do echo "        $a: $(cat "$T/$a.txt")"; done; bad=1; fi; }

Xvfb $D -screen 0 2600x1500x24 >/dev/null 2>&1 & xv=$!; sleep 2; DISPLAY=$D openbox >/dev/null 2>&1 & sleep 1
S=$(mktemp -d); echo ok > $S/mode; echo 1.0 > $S/version; python3 -I "$here/site.py" $S $port & web=$!
trap 'W wineserver -k; kill $xv $web; rm -rf $S' EXIT
W wineserver -k; rm -rf "$T"; mkdir -p "$T/sl"
"$repo/build.sh" "$T/sl" -d:TEST >/dev/null || exit 1
cp "$T/sl/Sliver.new.exe" "$T/next.exe"; mv "$T/sl/Sliver.new.exe" "$T/sl/Sliver.exe"
cp "$repo"/setups/streaming/*.ini "$T/sl/Layouts/"; cp "$repo"/setups/streaming/"Cue Card.txt" "$repo"/assets/Panels*.png "$T/sl/"; echo -n off > "$T/obs-state.txt"
ref=${REFASM:-$repo/.refasm}/v4.8; r="-noconfig -nostdlib -r:$ref/mscorlib.dll -r:$ref/System.dll -r:$ref/System.Drawing.dll -r:$ref/System.Windows.Forms.dll"
mcs $r -target:winexe -out:"$T/fake.exe" "$here/StandIn.cs" || exit 1; mcs $r -out:"$T/mv.exe" "$here/Mover.cs" || exit 1
for a in "t3 code" claude chatgpt brave discord obs64; do cp "$T/fake.exe" "$T/$a.exe"; done
cd "$T"; x=100; for a in "t3 code" brave claude chatgpt discord obs64; do G "$a.exe" $((1000+x)) 720 600 500; x=$((x+40)); done; sleep 10

key Coding
is "Code: T3 gets two thirds" "t3 code" "1000,700 1072x800"
is "Code: chat gets one third" claude "2072,700 514x800"
drag 1300 712 1004 740
is "corner drop is a quarter" "t3 code" "1000,700 800x400"
cp next.exe sl/x.exe; mv sl/x.exe sl/Sliver.new.exe; sleep 9
[ -e sl/Sliver.new.exe ] && { echo "WRONG the update wasn't picked up"; bad=1; } || echo "ok    update picked up while running"
is "arrangement survives the update" "t3 code" "1000,700 800x400"
key Coding
is "layout key puts it back" "t3 code" "1000,700 1072x800"
drag 2300 712 2590 1100
is "side drop is a half" claude "1800,700 800x800"
key Coding
drag 2300 712 1300 1100
is "drop on another app makes tabs" claude "1014,700 1058x800"
key Gaming
drag 1600 12 1004 740
is "corner of an empty screen is a quarter" brave "1000,700 800x400"
drag 1600 12 2590 1390
is "opposite corner too" discord "1800,1100 800x400"
key Design
is "Design: one full stack" chatgpt "1000,700 1586x800"
# a newer version on the pretend GitHub: Sliver finds it 20 seconds after it starts
W wine taskkill /f /im Sliver.exe >/dev/null 2>&1; n=$(mktemp -d); cp -r "$repo/src" "$repo/assets" "$repo/build.sh" $n/
sed -i 's/AssemblyVersion("[0-9.]*")/AssemblyVersion("99.1.0.0")/' $n/src/Sliver.cs; REFASM=$(cd "$(dirname "$ref")" && pwd) $n/build.sh $n/out -d:TEST >/dev/null; cp $n/out/Sliver.new.exe $S/file; echo 99.1 > $S/version; rm -rf $n
G 'C:\t\sl\Sliver.exe'; sleep 34
if grep -a -q "Started 99.1" sl/Sliver.log; then echo "ok    finds and loads a new version by itself"; else echo "WRONG it didn't update from the site"; bad=1; fi
if grep -a -i exception sl/Sliver.log; then echo "WRONG errors in the log"; bad=1; else echo "ok    no errors in the log"; fi
[ $bad = 0 ] && echo "All good" || echo "Something's off"
exit $bad
