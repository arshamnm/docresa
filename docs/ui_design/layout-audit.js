const {spawnSync}=require('node:child_process');
const {pathToFileURL}=require('node:url');
const path=require('node:path');
const fs=require('node:fs');
const os=require('node:os');
const candidates=[process.env.EDGE_PATH,'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe','C:/Program Files/Microsoft/Edge/Application/msedge.exe'].filter(Boolean);
const edge=candidates.find(p=>fs.existsSync(p));
if(!edge){console.error('Set EDGE_PATH to a Chromium browser executable.');process.exit(1);}
const profile=fs.mkdtempSync(path.join(os.tmpdir(),'docresa-audit-'));
const run=spawnSync(edge,['--headless','--disable-gpu','--no-first-run','--no-default-browser-check','--allow-file-access-from-files','--user-data-dir='+profile,'--virtual-time-budget=5000','--dump-dom',pathToFileURL(path.resolve('audit.html')).href],{encoding:'utf8',timeout:20000,maxBuffer:8*1024*1024});
const result=(run.stdout||'').match(/<pre id="result">([^<]*)<\/pre>/);
if(run.status!==0 || !result || result[1]!=='LAYOUT_PASS'){
  console.error('Layout audit failed:',result?.[1]||run.error?.message||run.stderr?.slice(-500));process.exit(1);
}
console.log('Layout audit passed at 1280px: frames, overflow, icons, artwork.');
