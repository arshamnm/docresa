const {spawnSync}=require('node:child_process');
const {pathToFileURL}=require('node:url');
const path=require('node:path'),fs=require('node:fs'),os=require('node:os');
const edge=process.env.EDGE_PATH||'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe';
const gallery=process.argv.includes('--gallery');
const mobile=process.argv.includes('--mobile');
const profile=fs.mkdtempSync(path.join(os.tmpdir(),'docresa-editor-audit-'));
const url=pathToFileURL(path.resolve(gallery?'selected-audit.html':'editor-audit.html'));
if(mobile)url.search='mobile';
const run=spawnSync(edge,['--headless','--disable-gpu','--no-first-run','--no-default-browser-check','--allow-file-access-from-files','--user-data-dir='+profile,'--window-size=1440,900','--virtual-time-budget=5000','--dump-dom',url.href],{encoding:'utf8',timeout:20000,maxBuffer:8*1024*1024});
const result=(run.stdout||'').match(/<pre id="result">([^<]*)<\/pre>/);
if(run.status!==0||result?.[1]!==(gallery?'GALLERY_PASS':'EDITOR_PASS')){
  console.error('Browser audit failed:',JSON.stringify({status:run.status,signal:run.signal,result:result?.[1],stdout:run.stdout?.length,error:run.error?.message}),run.stderr?.slice(-300));process.exit(1);
}
console.log(gallery?'Gallery audit passed: 15 views and their selectable states.':'Editor audit passed: controls, overflow, add/undo/redo, page, multi, variables, conflict.');
