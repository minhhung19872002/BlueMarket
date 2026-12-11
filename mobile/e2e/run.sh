#!/usr/bin/env bash
# The 8 Maestro flows (Phase 15 B2) then the bid screenshots (B5) on one booted emulator / simulator, against a test
# stack prepared by mobile/e2e/prepare.mjs (its KEY=VALUE output must be in the environment). Used by
# .github/workflows/android-e2e.yml and ios-e2e.yml; runs locally the same way:
#   E2E_PLATFORM=android APP=app.apk OUT=/tmp/e2e API_URL=http://127.0.0.1:18080 E2E_ADMIN_PASSWORD=… E2E_LOAD_PASSWORD=… \
#     bash mobile/e2e/run.sh            (plus the variables printed by prepare.mjs)
# E2E_PLATFORM android|ios · APP the .apk / .app to install (optional) · DEVICE the simulator UDID / adb serial (optional)
# OUT folder for the flows' screenshots and JUnit reports · FLOWS to run a subset ("register chat").
# Every flow runs even when an earlier one failed; the exit code says whether all passed.
set -uo pipefail

ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
MAESTRO_DIR="$ROOT/mobile/e2e/maestro"
PLATFORM="${E2E_PLATFORM:?E2E_PLATFORM=android|ios}"
OUT="${OUT:?OUT=<folder for reports and screenshots>}"
mkdir -p "$OUT/flows" "$OUT/junit"
DEVICE_ARGS=()
[ -n "${DEVICE:-}" ] && DEVICE_ARGS=(--device "$DEVICE")

if [ -n "${APP:-}" ]; then
  if [ "$PLATFORM" = android ]; then adb install -r "$APP"; else xcrun simctl install "${DEVICE:-booted}" "$APP"; fi
fi

# Every variable a flow may use (flows ignore the others)
VARS=(API_URL PHONE PASSWORD GIFT_PHONE GIFT_ID GIFT_FACE OFFICER_PHONE MEMBER_PHONE MEMBER_NAME CHAT_PHONE REG_PHONE ACT_PHONE
  MUST_CHANGE_PHONE MUST_CHANGE_PASSWORD NEW_PASSWORD PRODUCT_ID VOUCHER_CODE CLAIM_CODE LP_SLUG VARIANT_PRODUCT_ID VARIANT_SEARCH SHOP_SLUG POST_SLUG E2E_OTP_KEY)
ENV_ARGS=()
for v in "${VARS[@]}"; do ENV_ARGS+=(-e "$v=${!v:-}"); done

# The iOS XCTest driver is installed on first use and is slow to come up on a CI simulator ("iOS driver not ready in
# time"): give it time, and start it once before the flows
export MAESTRO_DRIVER_STARTUP_TIMEOUT="${MAESTRO_DRIVER_STARTUP_TIMEOUT:-600000}"
if [ "$PLATFORM" = ios ]; then
  for i in 1 2 3; do maestro "${DEVICE_ARGS[@]}" hierarchy > /dev/null 2>&1 && break; echo "Maestro driver warm-up $i failed"; done
fi

# A flow is run again once only when Maestro could not reach the device (driver start / connection refused): that is
# the test bench, not the app. Any failure of a step is reported as is.
DRIVER_ERRORS='iOS driver not ready in time|Connection refused|UNAVAILABLE: io exception|XCTestDriverClient|DeviceUnreachableException'
failed=()
maestro_flow() {
  local name="$1"
  # takeScreenshot writes into the working directory
  (cd "$OUT/flows" && maestro "${DEVICE_ARGS[@]}" test --format junit --output "$OUT/junit/$name.xml" "${ENV_ARGS[@]}" "$MAESTRO_DIR/$name.yaml") 2>&1 | tee "$OUT/$name.log"
  return "${PIPESTATUS[0]}"
}
run_flow() {
  local name="$1"
  echo "::group::Maestro $name ($PLATFORM)"
  local ok=0
  if maestro_flow "$name"; then ok=1
  # The JUnit report says why: a device / driver exception (not a failed step) means the bench lost the device. Maestro
  # prints "[Failed] <flow> (time)" in both cases, so that line cannot tell them apart.
  elif grep -qE "$DRIVER_ERRORS" "$OUT/$name.log" "$OUT/junit/$name.xml" 2>/dev/null; then
    echo "::warning title=Maestro $name ($PLATFORM)::device driver unreachable, running the flow once more"
    # The first try may have created the account before the device was lost: register a new number
    if [ "$name" = register ]; then
      REG_PHONE="099$(printf '%07d' $(( (RANDOM * 32768 + RANDOM) % 10000000 )))"
      ENV_ARGS=(); for v in "${VARS[@]}"; do ENV_ARGS+=(-e "$v=${!v:-}"); done
    fi
    maestro_flow "$name" && ok=1
  fi
  if [ "$ok" = 1 ]; then
    echo "✔ $name"
  else
    echo "::error title=Maestro $name ($PLATFORM)::flow failed"
    failed+=("$name")
  fi
  echo "::endgroup::"
}

prepare() { node "$ROOT/mobile/e2e/prepare.mjs" "$@"; }

for flow in ${FLOWS:-purchase register activate gift-voucher cancel-refund proxy chat session wallet-voucher search-sort image-search news-comment address-book wishlist voucher-claim shop-follow landing-page}; do
  if [ "$flow" = session ]; then
    # ATTT 2.1 with a 1-minute idle timeout, read by the app when it starts; back to the default afterwards
    prepare idle 1 && sleep 61   # the server caches parameters for 60 s
    run_flow session
    prepare idle 30
  else
    run_flow "$flow"
  fi
done

# ---- Bid screenshots (SPEC_MOBILE 9, Phase 15 B5): the seeded member with a gift voucher and orders
if [ "${SCREENSHOTS:-1}" = 1 ]; then
  echo "::group::Screenshots ($PLATFORM)"
  sleep 61   # idle timeout back to 30 minutes on the server before the app starts
  ORDER_LINE="$(prepare order "$GIFT_PHONE" "$PASSWORD" || true)"
  export SHOT_PHONE="$GIFT_PHONE" SHOT_PASSWORD="$PASSWORD" SHOT_PRODUCT_ID="$VARIANT_PRODUCT_ID" SHOT_SHOP_SLUG="$SHOP_SLUG" \
    SHOT_ORDER_CODE="${ORDER_LINE#ORDER_CODE=}" SHOT_POST_SLUG="$POST_SLUG"
  (cd "$ROOT/mobile" && node scripts/screenshots.mjs "$PLATFORM") || failed+=("screenshots")
  # The flows' own shots of UC / ATTT screens (OTP, forced password change, timeout…) join the set
  shots="$ROOT/screenshots/mobile/$PLATFORM"; mkdir -p "$shots"
  # (Maestro saves takeScreenshot under ~/.maestro/tests/<run>/<flow>/takeScreenshot, L256)
  find "$OUT/flows" -maxdepth 1 \( -name 'UC*.png' -o -name 'ATTT_*.png' \) -exec cp {} "$shots/" \;
  [ -d "$HOME/.maestro/tests" ] && find "$HOME/.maestro/tests" -path '*/takeScreenshot/*' \( -name 'UC*.png' -o -name 'ATTT_*.png' \) -exec cp {} "$shots/" \;
  (cd "$ROOT/mobile" && node scripts/screenshots.mjs index)
  echo "::endgroup::"
fi

if [ ${#failed[@]} -gt 0 ]; then
  echo "Failed: ${failed[*]}"
  exit 1
fi
echo "All flows passed on $PLATFORM"
