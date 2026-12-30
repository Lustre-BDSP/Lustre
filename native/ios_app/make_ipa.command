#!/bin/bash
# On a Mac: double-click it (or run it in Terminal). Builds the Xcode project beside it into Lustre.ipa, an app that is NOT signed: no Apple ID, no team and no
# iPhone is needed for that. Whoever puts it on an iPhone signs it with an Apple ID of their own. setup/stages/product.py puts this file into the project.
set -u
cd "$(dirname "$0")" || exit 1
stop() { echo; echo "NOT DONE: $*"; exit 1; }
[ -d Unity-iPhone.xcodeproj ] || stop "this file belongs into the folder with Unity-iPhone.xcodeproj"
xcodebuild -version > /dev/null 2>&1 || stop "Xcode is missing, or was never opened. Install it from the App Store and open it once. If it is there: sudo xcode-select -s /Applications/Xcode.app"
echo "Building Lustre. The first time takes a while; everything it says goes into build.log."
xcodebuild -project Unity-iPhone.xcodeproj -scheme Unity-iPhone -configuration Release -destination generic/platform=iOS -derivedDataPath build \
    CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO CODE_SIGN_IDENTITY= build > build.log 2>&1 || { grep -E "error:|\*\* BUILD" build.log | sort -u | head -20; stop "the build failed (build.log)"; }
app=$(ls -d build/Build/Products/Release-iphoneos/*.app 2>/dev/null | head -1)
[ -n "$app" ] || stop "no app came out (build.log)"
rm -rf ipa Lustre.ipa && mkdir -p ipa/Payload && cp -R "$app" ipa/Payload/Lustre.app || stop "the app could not be copied"
rm -rf ipa/Payload/Lustre.app/_CodeSignature ipa/Payload/Lustre.app/embedded.mobileprovision
# (the names of this Mac's folders are in the programs' debugging entries)
find ipa/Payload/Lustre.app -type f -exec sh -c 'file -b "$1" | grep -q "^Mach-O" && strip -S -x "$1"' _ {} \; 2> /dev/null
own=$(grep -rl "$HOME" ipa/Payload/Lustre.app)
[ -z "$own" ] || stop "the name of your home folder is still in: $own"
[ -z "$(find ipa/Payload/Lustre.app -name '*.lustre' -o -name 'Assembly-CSharp*.dll')" ] || stop "something of the game is in the app"
(cd ipa && zip -qry ../Lustre.ipa Payload) || stop "Lustre.ipa could not be written"
rm -rf ipa
echo; echo "DONE: $PWD/Lustre.ipa"; ls -lh Lustre.ipa; shasum -a 256 Lustre.ipa
