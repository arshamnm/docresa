const fs = require('node:fs');
const path = require('node:path');
const { SMTPServer } = require('smtp-server');

const messageDirectory = process.env.DOCRESA_SMTP_MESSAGE_DIRECTORY || '/var/lib/docresa-smtp';
fs.mkdirSync(messageDirectory, { recursive: true });

const server = new SMTPServer({
  secure: false,
  name: 'docresa-ci-smtp',
  key: fs.readFileSync('/run/smtp/key.pem'),
  cert: fs.readFileSync('/run/smtp/cert.pem'),
  authOptional: false,
  authMethods: ['LOGIN', 'PLAIN'],
  logger: false,
  onAuth(auth, _session, callback) {
    if (auth.username === 'docresa-ci' && auth.password === 'smtp-ci-only')
      return callback(null, { user: auth.username });
    return callback(new Error('SMTP authentication failed'));
  },
  onData(stream, _session, callback) {
    const chunks = [];
    stream.on('data', chunk => chunks.push(chunk));
    stream.on('error', error => callback(error));
    stream.on('end', () => {
      const raw = Buffer.concat(chunks).toString('utf8');
      const separator = raw.search(/\r?\n\r?\n/);
      const headers = separator < 0 ? '' : raw.slice(0, separator);
      let body = separator < 0 ? raw : raw.slice(separator).replace(/^\r?\n\r?\n/, '');
      if (/content-transfer-encoding:\s*base64/i.test(headers))
        body = Buffer.from(body.replace(/\s/g, ''), 'base64').toString('utf8');
      else if (/content-transfer-encoding:\s*quoted-printable/i.test(headers))
        body = body.replace(/=\r?\n/g, '').replace(/=([A-Fa-f0-9]{2})/g, (_match, hex) => String.fromCharCode(parseInt(hex, 16)));
      const file = path.join(messageDirectory, `${Date.now()}-${process.pid}-${Math.random().toString(16).slice(2)}.txt`);
      fs.writeFile(file, body, 'utf8', error => callback(error, error ? undefined : 'Message accepted'));
    });
  }
});

server.listen(2525, '0.0.0.0', () => process.stdout.write('CI SMTP relay ready\n'));
server.on('error', error => {
  process.stderr.write(`CI SMTP relay failed: ${error.name}\n`);
  process.exitCode = 1;
});
