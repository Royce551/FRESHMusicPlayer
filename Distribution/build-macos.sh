#!/bin/bash

set -e

cd ..

APP_BUNDLE=Distribution/FRESHMusicPlayer.app
RESOURCES_BUNDLE=$APP_BUNDLE/Contents/Resources

rm -rf $APP_BUNDLE || true

dotnet publish FRESHMusicPlayer/FRESHMusicPlayer.MacOS/FRESHMusicPlayer.MacOS.csproj \
  -c Release -r "osx-$BUILD_ARCH" --self-contained \
  -o "$APP_BUNDLE/Contents/MacOS"

mkdir -p $RESOURCES_BUNDLE
cp Distribution/icon.icns $RESOURCES_BUNDLE
cp Distribution/Info.plist $APP_BUNDLE/Contents/

codesign --deep --force -s - $APP_BUNDLE || true
