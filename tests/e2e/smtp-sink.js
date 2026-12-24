// Minimal local SMTP capture server for QA (no external deps). Usage: node smtp-sink.js <port> <outfile.jsonl>
// Accepts anything, stores every message, never relays. LOCAL TEST ONLY.
const net = require('net'), fs = require('fs');
const port = +process.argv[2] || 2525, out = process.argv[3] || 'mails.jsonl';
net.createServer(sock => {
  let mode = 'cmd', data = '', from = '', to = [], auth = 0;
  const w = s => sock.write(s + '\r\n');
  w('220 sink ESMTP'); let buf = '';
  sock.on('data', chunk => {
    buf += chunk.toString('latin1');
    for (;;) {
      if (mode === 'data') {
        const i = buf.indexOf('\r\n.\r\n'); if (i < 0) return;
        data = buf.slice(0, i); buf = buf.slice(i + 5); mode = 'cmd';
        fs.appendFileSync(out, JSON.stringify({ at: new Date().toISOString(), from, to, raw: Buffer.from(data, 'latin1').toString('utf8') }) + '\n');
        w('250 queued'); from = ''; to = []; continue;
      }
      const i = buf.indexOf('\r\n'); if (i < 0) return;
      const line = buf.slice(0, i); buf = buf.slice(i + 2); const u = line.toUpperCase();
      if (auth) { if (auth === 1) { auth = 2; w('334 UGFzc3dvcmQ6'); } else { auth = 0; w('235 ok'); } continue; }
      if (u.startsWith('EHLO')) { sock.write('250-sink\r\n250 8BITMIME\r\n'); }
      else if (u.startsWith('HELO')) w('250 sink');
      else if (u.startsWith('AUTH PLAIN')) w('235 ok');
      else if (u.startsWith('AUTH LOGIN')) { auth = 1; w('334 VXNlcm5hbWU6'); }
      else if (u.startsWith('MAIL FROM')) { from = line.slice(10).trim(); w('250 ok'); }
      else if (u.startsWith('RCPT TO')) { to.push(line.slice(8).trim()); w('250 ok'); }
      else if (u === 'DATA') { mode = 'data'; w('354 go'); }
      else if (u === 'QUIT') { w('221 bye'); sock.end(); return; }
      else w('250 ok');
    }
  });
  sock.on('error', () => {});
}).listen(port, '127.0.0.1', () => console.log('smtp sink on', port));
