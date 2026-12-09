#!/bin/bash
# Builds the Android release APK in a Linux container (spec 9), without an Expo / EAS account and without the
# Windows 260-character path limit that breaks the native (CMake / ninja) part of a Windows build. From the repo root:
#   docker run --rm -v "$PWD:/src:ro" -v "$PWD/artifacts:/out" -v chotet-apk-gradle:/root/.gradle #     -e EXPO_PUBLIC_API_URL=https://<api domain> reactnativecommunity/react-native-android:latest bash /src/mobile/scripts/build-apk-docker.sh
# The APK is signed with the debug key (side-loading, testing); store builds go through EAS (eas.json) with the owner's keys.
# ALLOW_CLEARTEXT=1 only for a local http:// test stack.
set -euo pipefail
mkdir -p /work/mobile /work/web/src
cd /src/mobile && tar --exclude=node_modules --exclude=android --exclude=ios -cf - . | tar -xf - -C /work/mobile
cp /src/web/src/types.ts /work/web/src/types.ts
cd /work/mobile
# app.config.ts imports './brand.config.ts': Node < 22.18 only loads .ts with type stripping switched on
case "$(node -p 'process.versions.node')" in
  22.1[89]*|22.[2-9]*|2[3-9].*|[3-9]?.*) ;;
  *) export NODE_OPTIONS="${NODE_OPTIONS:-} --experimental-strip-types --no-warnings" ;;
esac
npm ci --no-audit --no-fund --loglevel=error
CI=1 npx expo prebuild --platform android --no-install --clean > /dev/null
cd android
# Local test build only: the verification stack is plain http://10.0.2.2:18000 (store builds use https and keep cleartext off)
if [ "${ALLOW_CLEARTEXT:-0}" = 1 ]; then
  sed -i 's/<application /<application android:usesCleartextTraffic="true" /' app/src/main/AndroidManifest.xml
fi
export EXPO_PUBLIC_API_URL="${EXPO_PUBLIC_API_URL:-http://10.0.2.2:18000}"
# Memory is tunable for small build machines (GRADLE_XMX=1536m GRADLE_WORKERS=2 fits a 3.5 GB container)
./gradlew assembleRelease -PreactNativeArchitectures="${ARCHS:-arm64-v8a,x86_64}" --no-daemon -q \
  -Dorg.gradle.jvmargs="-Xmx${GRADLE_XMX:-3g} -XX:MaxMetaspaceSize=768m" -Dorg.gradle.workers.max="${GRADLE_WORKERS:-4}" \
  -Pkotlin.compiler.execution.strategy=in-process
cp app/build/outputs/apk/release/app-release.apk /out/${APK_NAME:-chotet-congdoan-release.apk}
ls -la /out
