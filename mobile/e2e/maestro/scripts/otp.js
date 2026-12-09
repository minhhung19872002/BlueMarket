// Maestro runScript (runs on the machine driving the device, not on the phone): the newest 6-digit OTP the simulated
// SMS provider "sent" to PHONE, read from the test stack's SMS inbox (GET /api/dev/sms, Development only; a demo site
// answers it only with the suite's key E2E_OTP_KEY). No real SMS is ever sent.
// In: API_URL (stack as seen from this machine), PHONE, optional AFTER (ISO time: ignore older texts), E2E_OTP_KEY
// Out: output.otp
var headers = typeof E2E_OTP_KEY !== 'undefined' && E2E_OTP_KEY ? { 'X-E2E-Key': E2E_OTP_KEY } : {};
var since = typeof AFTER !== 'undefined' && AFTER ? Date.parse(AFTER) : 0;
var phone = String(PHONE).replace(/\D/g, '').replace(/^84/, '0');
var code = null;
for (var i = 0; i < 40 && !code; i++) {
  var res = http.get(API_URL + '/api/dev/sms?to=' + phone, { headers: headers });
  if (res.ok) {
    var items = json(res.body).data || [];
    for (var j = 0; j < items.length && !code; j++) {
      var at = items[j].sentAt || items[j].createdAt;
      if (since && at && Date.parse(at) < since) continue;
      var m = /\b(\d{6})\b/.exec(items[j].content || '');
      if (m) code = m[1];
    }
  }
  if (!code) {
    // No sleep in Maestro's script engine: a short busy wait between polls
    var until = Date.now() + 500;
    while (Date.now() < until) { /* wait */ }
  }
}
if (!code) throw new Error('No OTP in the test SMS inbox for ' + phone);
output.otp = code;
