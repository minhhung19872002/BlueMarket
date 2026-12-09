// D11 / ATTT: pin the API host's public keys at build time. No pins given → plugin does nothing (dev, emulator over http).
//   SSL_PINS   comma-separated base64 SHA-256 of SubjectPublicKeyInfo — at least two (current key + backup key):
//              openssl x509 -in cert.pem -pubkey -noout | openssl pkey -pubin -outform der | openssl dgst -sha256 -binary | base64
//   SSL_PIN_HOST  host to pin (default: the brand's web host)   SSL_PIN_EXPIRES  yyyy-mm-dd after which Android stops pinning
const { withAndroidManifest, withDangerousMod, withInfoPlist } = require('expo/config-plugins');
const fs = require('fs');
const path = require('path');

const pinsFromEnv = () => (process.env.SSL_PINS ?? '').split(',').map((p) => p.trim()).filter(Boolean);

function withSslPinning(config, { host }) {
  const pins = pinsFromEnv();
  const pinHost = process.env.SSL_PIN_HOST || host;
  if (pins.length === 0) return config;
  if (pins.length < 2) throw new Error('SSL_PINS: give at least two pins (current + backup key) so a key rotation cannot lock users out');

  config = withDangerousMod(config, ['android', async (c) => {
    const dir = path.join(c.modRequest.platformProjectRoot, 'app', 'src', 'main', 'res', 'xml');
    fs.mkdirSync(dir, { recursive: true });
    const expires = process.env.SSL_PIN_EXPIRES ? ` expiration="${process.env.SSL_PIN_EXPIRES}"` : '';
    fs.writeFileSync(path.join(dir, 'network_security_config.xml'), `<?xml version="1.0" encoding="utf-8"?>
<network-security-config>
  <base-config cleartextTrafficPermitted="false" />
  <domain-config>
    <domain includeSubdomains="true">${pinHost}</domain>
    <pin-set${expires}>
${pins.map((p) => `      <pin digest="SHA-256">${p}</pin>`).join('\n')}
    </pin-set>
  </domain-config>
</network-security-config>
`);
    return c;
  }]);
  config = withAndroidManifest(config, (c) => {
    c.modResults.manifest.application[0].$['android:networkSecurityConfig'] = '@xml/network_security_config';
    return c;
  });
  config = withInfoPlist(config, (c) => {
    const ats = c.modResults.NSAppTransportSecurity ?? {};
    ats.NSPinnedDomains = {
      ...(ats.NSPinnedDomains ?? {}),
      [pinHost]: { NSIncludesSubdomains: true, NSPinnedLeafIdentities: pins.map((p) => ({ 'SPKI-SHA256-BASE64': p })) },
    };
    c.modResults.NSAppTransportSecurity = ats;
    return c;
  });
  return config;
}

module.exports = withSslPinning;
