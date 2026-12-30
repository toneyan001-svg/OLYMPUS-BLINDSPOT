const fs=require('node:fs');
const crypto=require('node:crypto');
const m=require('../ui/model.js');
const assert=require('node:assert/strict');
const {sha256,payload}=JSON.parse(fs.readFileSync(process.argv[2],'utf8'));
assert(sha256===crypto.createHash('sha256').update(payload).digest('hex'));
const snapshot=m.parse(JSON.parse(payload));
assert(snapshot.hosts.length===1 && snapshot.hosts[0].checks.length===11);
console.log('Windows JSON export, checksum and schema validated.');
