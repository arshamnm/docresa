const $=id=>document.getElementById(id);
const paths={
  back:'<path d="m9 5 7 7-7 7"/>', undo:'<path d="m9 5-6 6 6 6M3 11h10a7 7 0 0 1 7 7"/>',
  redo:'<path d="m15 5 6 6-6 6m6-6H11a7 7 0 0 0-7 7"/>',
  help:'<circle cx="12" cy="12" r="9"/><path d="M9 9a3 3 0 0 1 6 0c0 2-3 3-3 5m0 3h.01"/>',
  text:'<path d="M4 5h16M12 5v15M8 20h8"/>', image:'<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="8" cy="9" r="2"/><path d="m4 18 6-6 4 4 3-3 4 5"/>',
  rect:'<rect x="4" y="4" width="16" height="16" rx="1"/>', ellipse:'<circle cx="12" cy="12" r="8"/>',
  line:'<path d="m4 19 16-14"/>', svg:'<path d="m8 5-5 7 5 7m8-14 5 7-5 7m-3-16-2 18"/>',
  eye:'<path d="M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12z"/><circle cx="12" cy="12" r="3"/>',
  lock:'<rect x="5" y="10" width="14" height="11" rx="2"/><path d="M8 10V7a4 4 0 0 1 8 0v3"/>',
  frame:'<path d="M3 8V3h5m8 0h5v5m0 8v5h-5M8 21H3v-5"/>',
  copy:'<rect x="8" y="8" width="12" height="13" rx="2"/><path d="M16 8V3H4v13h4"/>',
  trash:'<path d="M4 7h16M9 7V4h6v3M7 7l1 14h8l1-14M10 11v6m4-6v6"/>',
  group:'<rect x="3" y="3" width="18" height="18" rx="2"/><rect x="7" y="7" width="7" height="7"/><path d="M14 10h3v7h-7v-3"/>',
  align:'<path d="M3 4v16M7 7h13v4H7zM7 15h9v4H7z"/>'
};
const icon=k=>'<svg class="icon" viewBox="0 0 24 24" aria-hidden="true">'+paths[k]+'</svg>';
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const fa=n=>String(n).replace(/\d/g,d=>'۰۱۲۳۴۵۶۷۸۹'[d]);
const number=s=>Number(String(s).replace(/[۰-۹]/g,d=>'۰۱۲۳۴۵۶۷۸۹'.indexOf(d)).replace(/[٠-٩]/g,d=>'٠١٢٣٤٥٦٧٨٩'.indexOf(d)));
const art='<svg viewBox="0 0 650 460" preserveAspectRatio="none" aria-hidden="true"><defs><pattern id="weave" width="12" height="12" patternUnits="userSpaceOnUse"><path d="M0 6 6 0 12 6 6 12Z" fill="none" stroke="#b4a36e" stroke-width=".6"/></pattern></defs><rect x="14" y="14" width="622" height="432" fill="none" stroke="#a48d53" stroke-width="2"/><rect x="21" y="21" width="608" height="418" fill="none" stroke="#b9a875"/><path d="M22 22h118L22 140zM628 438H510l118-118z" fill="#24566a"/><path d="M22 22h104L22 126zM628 438H524l104-104z" fill="url(#weave)"/><path d="M22 151 151 22M628 309 499 438M22 163 163 22M628 297 487 438" stroke="#ac945c" stroke-width="1.5"/><path d="M22 410h76l-76-76zM628 50h-76l76 76z" fill="url(#weave)"/><path d="M110 365h430" stroke="#a48d53"/><circle cx="325" cy="365" r="3" fill="#a48d53"/></svg>';
let elements=[
  {id:1,type:'svg',name:'قاب تزئینی',x:0,y:0,w:100,h:100,locked:true,visible:true},
  {id:2,type:'text',name:'عنوان گواهی',text:'گواهی حضور',x:20,y:20,w:60,h:12,size:32,color:'#254f60',align:'center',dir:'rtl',visible:true},
  {id:3,type:'text',name:'نام شرکت‌کننده',text:'{{participant_name}}',x:20,y:42,w:60,h:12,size:24,color:'#254f60',align:'center',dir:'rtl',visible:true},
  {id:4,type:'text',name:'شناسه',text:'ID: 00123',x:35,y:82,w:30,h:7,size:13,color:'#665a3c',align:'center',dir:'ltr',visible:true},
  {id:5,type:'text',name:'مرکز آموزش',text:'مرکز آموزش نمونه',x:25,y:11,w:50,h:7,size:14,color:'#665a3c',align:'center',dir:'rtl',visible:true},
  {id:6,type:'text',name:'توضیح گواهی',text:'به پاس حضور در کارگاه طراحی',x:22,y:59,w:56,h:8,size:16,color:'#254f60',align:'center',dir:'rtl',visible:true}
];
let variables=[{key:'participant_name',label:'نام شرکت‌کننده',required:true,default:''}];
let selected=[3], page={w:297,h:210,bg:'#fffdf6'}, zoom=100, preview=false, tab='layers', next=7, tool='select';
let past=[], future=[], dirty=false, assetUrls=[];
const snapshot=()=>JSON.stringify({elements,variables,page,selected,next});
function restore(s){const v=JSON.parse(s);({elements,variables,page,selected,next}=v);render();}
function checkpoint(){past.push(snapshot());future=[];dirty=true;status('تغییرات ذخیره نشده');}
function status(s){$('save-status').textContent='● '+s;}
function message(s){$('message').textContent=s;}
function current(){return elements.filter(e=>selected.includes(e.id));}
function typeName(t){return ({text:'متن',image:'تصویر',rect:'مستطیل',ellipse:'بیضی',line:'خط',svg:'برداری',group:'گروه'})[t]||t;}
function resolved(t){return t.replace(/\{\{([^}]+)\}\}/g,(_,key)=>preview?(variables.find(v=>v.key===key)?.sample||variables.find(v=>v.key===key)?.default||'مریم نیک‌روش'):'⟦'+(variables.find(v=>v.key===key)?.label||key)+'⟧');}
function drawPage(){
  const p=$('page');p.style.aspectRatio=page.w+'/'+page.h;p.style.background=page.bg;
  if(page.background){p.style.backgroundImage='url("'+page.background+'")';p.style.backgroundSize='cover';}
  p.style.width=zoom===100?'100%':'calc('+zoom+'% - 40px)';
  p.style.maxWidth=zoom===100?'':'none';
  p.classList.toggle('guides',$('guides').checked);
  p.innerHTML=elements.filter(e=>e.visible && (e.type!=='group'||selected.includes(e.id))).map(e=>{
    let content='';
    if(e.type==='svg') content=e.src?'<img src="'+esc(e.src)+'" alt="">':art;
    else if(e.type==='text') content='<span dir="'+esc(e.dir||'auto')+'" '+(e.wrap==='nowrap'?'class="no-wrap"':'')+'>'+esc(resolved(e.text||''))+'</span>';
    else if(e.type==='image') content='<img src="'+esc(e.src||'')+'" alt="">';
    const style='left:'+e.x+'%;top:'+e.y+'%;width:'+e.w+'%;height:'+e.h+'%;opacity:'+(e.opacity??100)/100+';transform:rotate('+(e.rotation||0)+'deg);color:'+(e.color||'#254f60')+';font-size:clamp(9px,'+((e.size||16)/6.5)+'cqw,56px);font-weight:'+(e.weight||400)+';line-height:'+(e.lineHeight||1.5)+';font-family:'+(e.font==='naskh'?'"Noto Naskh Arabic",Tahoma,serif':'Vazirmatn,Tahoma,sans-serif')+';text-align:'+(e.align||'center')+';justify-content:'+(e.align==='right'?'flex-end':e.align==='left'?'flex-start':'center')+';'+
      (['rect','ellipse','line'].includes(e.type)?'background:'+(e.fill||'#dcebf0')+';border:'+(e.strokeWidth||1)+'px solid '+(e.stroke||'#17657a')+';border-radius:'+(e.type==='ellipse'?'50%':'0')+';':'');
    return '<div class="element '+(selected.includes(e.id)?'selected':'')+(e.locked?' is-locked':'')+(e.type==='group'?' group-outline':'')+'" data-id="'+e.id+'" style="'+style+'">'+content+(selected.includes(e.id)&&!e.locked&&e.type!=='group'?'<i class="resize-handle" data-resize="true"></i>':'')+'</div>';
  }).join('');
  $('zoom').textContent=fa(zoom)+'٪';
}
function drawLayers(){
  $('layer-list').innerHTML=[...elements].reverse().map(e=>'<div class="layer-item '+(selected.includes(e.id)?'selected':'')+'">'+
    '<button class="layer-name" data-select="'+e.id+'" title="انتخاب لایه">'+icon(e.type==='group'?'frame':e.type)+'<span>'+esc(e.name)+'</span></button>'+
    '<button class="mini" data-visible="'+e.id+'" aria-label="نمایش یا پنهان کردن '+esc(e.name)+'" title="'+(e.visible?'پنهان کردن':'نمایش')+'">'+(e.visible?icon('eye'):'×')+'</button>'+
    '<button class="mini '+(e.locked?'locked':'')+'" data-lock="'+e.id+'" aria-label="قفل '+esc(e.name)+'" title="قفل">'+icon('lock')+'</button></div>').join('');
}
function field(label,key,value,type='text',opts=''){
  return '<label>'+label+'<input type="'+(type==='number'?'text':type)+'" '+(type==='number'?'inputmode="decimal"':'')+' data-field="'+key+'" value="'+esc(type==='number'?fa(value):value)+'" '+opts+'></label>';
}
function selectField(label,key,value,opts){
  return '<label>'+label+'<select data-field="'+key+'">'+opts.map(([v,t])=>'<option value="'+v+'" '+(value===v?'selected':'')+'>'+t+'</option>').join('')+'</select></label>';
}
function section(title,body){return '<section class="prop-section"><h3>'+title+'</h3>'+body+'</section>';}
function drawProps(){
  let list=current(), e=list[0], html='';
  $('prop-type').textContent=list.length>1?'چند انتخاب':e?typeName(e.type):'صفحه';
  $('selection-label').textContent=list.length>1?'چند لایه انتخاب‌شده':e?typeName(e.type)+' انتخاب‌شده':'ویژگی‌های صفحه';
  if(!e){
    html=section('اندازه صفحه',selectField('پیش‌تنظیم','preset',page.w===297&&page.h===210?'a4l':'custom',[['a4l','A4 افقی'],['a4p','A4 عمودی'],['a5l','A5 افقی'],['custom','سفارشی']])+
      '<div class="field-grid">'+field('عرض','page-w',page.w,'number','min="1"')+field('ارتفاع','page-h',page.h,'number','min="1"')+'</div>')+
      section('پس‌زمینه',field('رنگ','page-bg',page.bg,'color')+'<button data-action="background">انتخاب تصویر</button>');
  } else if(list.length>1){
    html=section('انتخاب چندگانه','<p class="muted">'+fa(list.length)+' لایه انتخاب شده است. مقادیر متفاوت جداگانه نمایش داده می‌شوند.</p>')+
      section('چیدمان','<div class="segmented"><button data-action="align">تراز</button><button data-action="distribute">توزیع</button><button data-action="group">گروه</button></div>');
  } else {
    html=section('لایه',field('نام','name',e.name));
    html+=section('موقعیت و اندازه','<div class="field-grid">'+[['x','افقی'],['y','عمودی'],['w','عرض'],['h','ارتفاع']].map(([k,l])=>field(l,k,Math.round(e[k]*(k==='x'||k==='w'?page.w:page.h)/10)/10,'number','step="0.1"')).join('')+'</div>'+
      '<div class="field-grid">'+field('چرخش','rotation',e.rotation||0,'number')+field('شفافیت ٪','opacity',e.opacity??100,'number','min="0" max="100"')+'</div>');
    if(e.type==='text'){
      html+=section('متن','<label>محتوا<textarea data-field="text" dir="auto">'+esc(e.text)+'</textarea></label><button data-action="insert">درج متغیر</button>');
      html+=section('قلم و پاراگراف',selectField('قلم','font',e.font||'vazir',[['vazir','وزیرمتن'],['naskh','نسخ']])+
        '<div class="field-grid">'+field('اندازه','size',e.size||16,'number','min="1"')+selectField('وزن','weight',e.weight||'400',[['400','معمولی'],['700','پررنگ']])+'</div>'+
        field('رنگ','color',e.color||'#254f60','color')+
        selectField('تراز','align',e.align||'center',[['right','راست'],['center','وسط'],['left','چپ']])+
        selectField('جهت','dir',e.dir||'auto',[['rtl','راست به چپ'],['ltr','چپ به راست'],['auto','خودکار']])+
        field('ارتفاع خط','lineHeight',e.lineHeight||1.5,'number','min="0.5" step="0.1"')+
        selectField('شکستن خط','wrap',e.wrap||'wrap',[['wrap','در کادر'],['nowrap','بدون شکستن']])+
        selectField('سرریز','overflow',e.overflow||'clip',[['clip','برش'],['error','خطا']]));
    }
    if(['rect','ellipse','line'].includes(e.type)) html+=section('ظاهر شکل',field('پرکردن','fill',e.fill||'#dcebf0','color')+field('رنگ خط','stroke',e.stroke||'#17657a','color')+field('ضخامت','strokeWidth',e.strokeWidth||1,'number','min="0"'));
    if(e.type==='image'||e.type==='svg') html+=section('دارایی','<button data-action="replace">جایگزینی</button>'+selectField('اندازه تصویر','fit',e.fit||'contain',[['contain','تمام تصویر'],['cover','پوشش']]));
    if(e.type==='group') html+=section('گروه','<button data-action="ungroup">جداسازی گروه</button>');
  }
  $('prop-content').innerHTML=html;
}
function drawVariables(){
  $('variables-view').innerHTML=variables.map((v,i)=>'<div class="variable-card"><strong>'+esc(v.label)+'</strong><div dir="ltr" class="muted">'+esc(v.key)+'</div><div class="muted">'+(v.required?'الزامی':'اختیاری')+'</div><button data-var="'+i+'">ویرایش</button></div>').join('')+'<button data-action="add-var">افزودن متغیر</button>';
  $('layers-view').hidden=tab!=='layers';$('variables-view').hidden=tab!=='variables';
  $('layers-tab').classList.toggle('active',tab==='layers');$('vars-tab').classList.toggle('active',tab==='variables');
}
function render(){drawPage();drawLayers();drawProps();drawVariables();}
function choose(id,multi=false){
  selected=multi?(selected.includes(id)?selected.filter(x=>x!==id):[...selected,id]):[id];render();
}
function dialog(title,body,actions=[]){
  $('dialog-title').textContent=title;$('dialog-body').innerHTML=body;
  $('dialog-actions').innerHTML=actions.map(([a,t])=>'<button type="button" data-dialog="'+a+'">'+t+'</button>').join('')+'<button value="cancel">بستن</button>';
  $('dialog').showModal();
}
let dialogHandler=()=>{};
function modal(title,body,actions,handler){dialogHandler=handler;dialog(title,body,actions);}
function add(type,extra={}){
  checkpoint();const id=next++;
  elements.push({id,type,name:typeName(type),x:25,y:30,w:50,h:type==='text'?10:30,visible:true,...(type==='text'?{text:'متن جدید',size:20,color:'#254f60',dir:'rtl',align:'center'}:{}),...extra});
  selected=[id];tab='layers';render();message(typeName(type)+' افزوده شد.');
}
function variableForm(i){
  const v=variables[i]||{key:'',label:'',required:false,default:'',sample:''};
  modal(i===undefined?'متغیر جدید':'ویرایش متغیر','<div class="variable-form">'+
    [['label','برچسب فارسی'],['key','کلید'],['default','مقدار پیش‌فرض'],['sample','مقدار نمونه']].map(([k,l])=>'<label>'+l+'<input id="v-'+k+'" value="'+esc(v[k])+'"></label>').join('')+
    '<label><input type="checkbox" id="v-required" '+(v.required?'checked':'')+'> الزامی</label><p id="v-error" role="alert"></p></div>',
    [['apply','ثبت'],...(i===undefined?[]:[['remove','حذف']])],a=>{
      if(a==='remove'){
        modal('حذف متغیر','<p>در متن‌های استفاده‌کننده، متغیر با مقدار پیش‌فرض یا متن خالی جایگزین می‌شود.</p>',[['confirm','تأیید حذف']],()=>{
          checkpoint();elements.forEach(e=>{if(e.text)e.text=e.text.split('{{'+v.key+'}}').join(v.default||'');});variables.splice(i,1);render();});return;
      }
      const val={};['label','key','default','sample'].forEach(k=>val[k]=$('v-'+k).value.trim());val.required=$('v-required').checked;
      if(!val.label||! /^[a-zA-Z_][a-zA-Z0-9_]*$/.test(val.key)||variables.some((x,j)=>j!==i&&x.key===val.key)){
        $('v-error').textContent='برچسب و کلید یکتا با حروف لاتین وارد کنید.';return false;
      }
      checkpoint();if(i===undefined)variables.push(val);else {elements.forEach(e=>{if(e.text)e.text=e.text.split('{{'+v.key+'}}').join('{{'+val.key+'}}');});variables[i]=val;}render();
    });
}
const tools=[['text','متن'],['image','تصویر'],['rect','مستطیل'],['ellipse','بیضی'],['line','خط'],['svg','برداری']];
$('tools').innerHTML=tools.map(([k,t])=>'<button data-tool="'+k+'" title="افزودن '+t+'">'+icon(k)+t+'</button>').join('');
[['duplicate','copy'],['delete','trash'],['group','group'],['ungroup','group'],['align','align'],['distribute','align']].forEach(([action,shape])=>{
  document.querySelector('[data-action="'+action+'"]').insertAdjacentHTML('afterbegin',icon(shape));
});
['back','undo','redo','help'].forEach(k=>{$(k).innerHTML=icon(k);$(k).setAttribute('aria-label',({back:'بازگشت',undo:'واگرد',redo:'از نو',help:'میانبرها'})[k]);});
function undo(){
  if(!past.length){message('ویرایشی برای واگرد وجود ندارد.');return;}
  future.push(snapshot());restore(past.pop());dirty=true;status('تغییرات ذخیره نشده');
}
function redo(){
  if(!future.length){message('ویرایشی برای از نو وجود ندارد.');return;}
  past.push(snapshot());restore(future.pop());dirty=true;status('تغییرات ذخیره نشده');
}
function removeSelected(){
  if(!selected.length)return;
  if(current().some(e=>e.locked)){message('ابتدا قفل لایه را باز کنید.');return;}
  checkpoint();elements=elements.filter(e=>!selected.includes(e.id));selected=[];render();
}
function alignDialog(distribute=false){
  if(distribute&&selected.length<3){message('برای توزیع حداقل سه لایه انتخاب کنید.');return;}
  if(!selected.length){message('ابتدا یک لایه انتخاب کنید.');return;}
  const choices=distribute?[['x','افقی'],['y','عمودی']]:[['left','لبه چپ'],['center','مرکز افقی'],['right','لبه راست'],['top','بالا'],['middle','مرکز عمودی'],['bottom','پایین']];
  modal(distribute?'توزیع لایه‌ها':'تراز با صفحه','<p>جهت را انتخاب کنید.</p>',choices,axis=>{
    checkpoint();
    if(distribute){
      const list=current().sort((a,b)=>a[axis]-b[axis]);
      const dim=axis==='x'?'w':'h',start=list[0][axis],last=list.at(-1);
      const gap=(last[axis]+last[dim]-start-list.reduce((n,e)=>n+e[dim],0))/(list.length-1);
      let pos=start;list.forEach(e=>{e[axis]=pos;pos+=e[dim]+gap;});
    }else current().forEach(e=>{
      if(axis==='left')e.x=0;if(axis==='center')e.x=(100-e.w)/2;if(axis==='right')e.x=100-e.w;
      if(axis==='top')e.y=0;if(axis==='middle')e.y=(100-e.h)/2;if(axis==='bottom')e.y=100-e.h;
    });
    render();
  });
}
function moveLayer(delta){
  if(selected.length!==1)return;
  const i=elements.findIndex(e=>e.id===selected[0]),j=i+delta;
  if(j<0||j>=elements.length)return;
  checkpoint();[elements[i],elements[j]]=[elements[j],elements[i]];render();
}
function action(a){
  const e=current()[0];
  if(a==='select-tool'||a==='pan'){tool=a==='pan'?'pan':'select';$('select-tool').classList.toggle('active',tool==='select');$('pan-tool').classList.toggle('active',tool==='pan');$('viewport').classList.toggle('panning',tool==='pan');}
  else if(a==='undo')undo();
  else if(a==='redo')redo();
  else if(a==='delete')removeSelected();
  else if(a==='duplicate'&&e){checkpoint();const copies=current().map(x=>({...x,id:next++,name:x.name+' · رونوشت',x:Math.min(95,x.x+3),y:Math.min(95,x.y+3)}));elements.push(...copies);selected=copies.map(x=>x.id);render();}
  else if(a==='up'||a==='down')moveLayer(a==='up'?1:-1);
  else if(a==='layers'||a==='variables'){tab=a;drawVariables();}
  else if(a==='add-var')variableForm();
  else if(a==='insert'){
    if(e?.type!=='text')return;
    modal('درج متغیر','<p>متغیر را برای درج در انتهای متن انتخاب کنید.</p>',variables.map((v,i)=>[String(i),esc(v.label)]),i=>{
      checkpoint();e.text+=( '{{'+variables[Number(i)].key+'}}');render();
    });
  }
  else if(a==='align'||a==='distribute')alignDialog(a==='distribute');
  else if(a==='group'){
    if(selected.length<2){message('حداقل دو لایه انتخاب کنید.');return;}
    checkpoint();const ids=[...selected],list=current(),x=Math.min(...list.map(e=>e.x)),y=Math.min(...list.map(e=>e.y));
    const id=next++;elements.push({id,type:'group',name:'گروه',x,y,w:Math.max(...list.map(e=>e.x+e.w))-x,h:Math.max(...list.map(e=>e.y+e.h))-y,children:ids,visible:true});
    selected=[id];render();
  }
  else if(a==='ungroup'&&e?.type==='group'){checkpoint();selected=e.children||[];elements=elements.filter(x=>x.id!==e.id);render();}
  else if(a==='zoom-in'||a==='zoom-out'||a==='fit'){zoom=a==='fit'?100:Math.max(50,Math.min(200,zoom+(a==='zoom-in'?25:-25)));drawPage();}
  else if(a==='preview'){preview=!preview;$('preview').classList.toggle('active',preview);$('preview').textContent=preview?'نمایش متغیرها':'پیش‌نمایش نمونه';drawPage();}
  else if(a==='save'){dirty=false;status('ذخیره شده در نمونه');message('این نمونه فقط در حافظه مرورگر نگهداری می‌شود.');}
  else if(a==='help')modal('میانبرهای ویرایشگر','<p>واگرد Ctrl+Z · از نو Ctrl+Shift+Z</p><p>انتخاب چندگانه با Ctrl یا ⌘. جابه‌جایی با کلیدهای جهت و حذف با Delete.</p>',[],()=>{});
  else if(a==='back'||a==='generate'){
    modal(a==='back'?'بازگشت به فضای کار':'آماده‌سازی تولید',a==='back'&&dirty?'<p>تغییرات ذخیره نشده‌اند. برای خروج ابتدا ذخیره کنید یا تغییرات را کنار بگذارید.</p>':a==='back'?'<p>بازگشت به فضای کار.</p>':'<p>پیش از ورود به تنظیم تولید، سند باید با موفقیت ذخیره شود.</p>',
      a==='back'?[['go','بازگشت']]:[['save','ذخیره و ادامه']],choice=>{
        if(a==='back')location.href='selected.html#V05';else {dirty=false;status('ذخیره شده در نمونه');message('در برنامه واقعی، پس از ذخیره موفق تنظیم تولید باز می‌شود.');}
      });
  }
  else if(a==='background'||a==='replace'){$('asset').dataset.mode=a;$('asset').click();}
}
document.addEventListener('click',ev=>{
  const b=ev.target.closest('button');if(!b)return;
  if(b.dataset.dialog){const handler=dialogHandler,result=handler(b.dataset.dialog);if(result!==false&&handler===dialogHandler)$('dialog').close();return;}
  if(b.dataset.tool){
    const t=b.dataset.tool;
    if(t==='image'||t==='svg'){$('asset').accept=t==='svg'?'image/svg+xml':'image/png,image/jpeg';$('asset').dataset.mode=t;$('asset').click();}
    else add(t);
  } else if(b.dataset.select)choose(Number(b.dataset.select),ev.ctrlKey||ev.metaKey||ev.shiftKey);
  else if(b.dataset.visible){checkpoint();const e=elements.find(x=>x.id===Number(b.dataset.visible));e.visible=!e.visible;render();}
  else if(b.dataset.lock){checkpoint();const e=elements.find(x=>x.id===Number(b.dataset.lock));e.locked=!e.locked;render();}
  else if(b.dataset.var!==undefined)variableForm(Number(b.dataset.var));
  else if(b.dataset.action)action(b.dataset.action);
});
$('prop-content').addEventListener('change',ev=>{
  const t=ev.target,k=t.dataset.field;if(!k)return;
  const numeric=t.inputMode==='decimal',val=numeric?number(t.value):t.value;
  if(numeric&&!Number.isFinite(val))return;
  checkpoint();
  if(k==='preset'){
    const sizes={a4l:[297,210],a4p:[210,297],a5l:[210,148]};
    if(sizes[val])[page.w,page.h]=sizes[val];
  } else if(k.startsWith('page-')){
    if(k==='page-w'&&val>0)page.w=val;
    if(k==='page-h'&&val>0)page.h=val;
    if(k==='page-bg')page.bg=val;
  } else current().forEach(e=>{
    if(k==='opacity'&&(val<0||val>100)){message('شفافیت باید بین صفر و صد باشد.');return;}
    if(['w','h','size','lineHeight'].includes(k)&&val<=0){message('مقدار باید بزرگ‌تر از صفر باشد.');return;}
    const value=['x','w'].includes(k)?val*100/page.w:['y','h'].includes(k)?val*100/page.h:val;
    if(e.type==='group'&&(k==='x'||k==='y')){
      const delta=value-e[k];elements.filter(c=>e.children.includes(c.id)).forEach(c=>c[k]+=delta);
    }
    e[k]=value;
  });
  drawPage();drawLayers();
});
$('asset').addEventListener('change',ev=>{
  const file=ev.target.files[0];if(!file)return;
  const url=URL.createObjectURL(file);assetUrls.push(url);
  const mode=ev.target.dataset.mode;
  if(mode==='background'){checkpoint();page.bg='#ffffff';page.background=url;render();message('پس‌زمینه تصویری در نمونه انتخاب شد.');}
  else if(mode==='replace'&&current()[0]){checkpoint();current()[0].src=url;current()[0].type='image';render();}
  else add(mode==='svg'?'svg':'image',{src:url,name:file.name});
  ev.target.value='';
});
$('page').addEventListener('pointerdown',ev=>{
  if(tool==='pan')return;
  const node=ev.target.closest('.element');
  if(!node){selected=[];render();return;}
  const id=Number(node.dataset.id),e=elements.find(x=>x.id===id);
  if(ev.ctrlKey||ev.metaKey||ev.shiftKey){choose(id,true);return;}
  if(!selected.includes(id))choose(id);
  if(e.locked)return;
  const resize=!!ev.target.dataset.resize,rect=$('page').getBoundingClientRect();
  const origin={x:e.x,y:e.y,w:e.w,h:e.h,px:ev.clientX,py:ev.clientY};
  const moving=selected.includes(id)&&selected.length>1?current().filter(c=>!c.locked&&c.id!==id):[];
  const children=e.type==='group'?elements.filter(c=>e.children.includes(c.id)).map(c=>({id:c.id,x:c.x,y:c.y})):[],
    peers=moving.map(c=>({id:c.id,x:c.x,y:c.y}));
  let started=false;
  function move(m){
    const dx=(m.clientX-origin.px)*100/rect.width,dy=(m.clientY-origin.py)*100/rect.height;
    if(!started&&Math.abs(dx)+Math.abs(dy)<0.3)return;
    if(!started){checkpoint();started=true;}
    const snap=v=>$('snap').checked?Math.round(v*2)/2:v;
    if(resize){e.w=Math.max(2,snap(origin.w+dx));e.h=Math.max(2,snap(origin.h+dy));}
    else {e.x=snap(origin.x+dx);e.y=snap(origin.y+dy);[...children,...peers].forEach(c=>{const child=elements.find(x=>x.id===c.id);child.x=c.x+e.x-origin.x;child.y=c.y+e.y-origin.y;});}
    drawPage();
  }
  function end(){document.removeEventListener('pointermove',move);document.removeEventListener('pointerup',end);if(started)drawProps();}
  document.addEventListener('pointermove',move);document.addEventListener('pointerup',end);
});
$('viewport').addEventListener('pointerdown',ev=>{
  if(tool!=='pan')return;
  const v=$('viewport'),x=ev.clientX,y=ev.clientY,left=v.scrollLeft,top=v.scrollTop;
  function move(m){v.scrollLeft=left+x-m.clientX;v.scrollTop=top+y-m.clientY;}
  function end(){document.removeEventListener('pointermove',move);document.removeEventListener('pointerup',end);}
  document.addEventListener('pointermove',move);document.addEventListener('pointerup',end);
});
$('guides').addEventListener('change',drawPage);
$('title').addEventListener('change',()=>{dirty=true;status('تغییرات ذخیره نشده');});
document.addEventListener('keydown',ev=>{
  if(ev.target.closest('input,textarea,select,dialog')||$('dialog').open)return;
  if((ev.ctrlKey||ev.metaKey)&&ev.key.toLowerCase()==='z'){ev.preventDefault();ev.shiftKey?redo():undo();}
  else if(ev.key==='Delete'||ev.key==='Backspace'){ev.preventDefault();removeSelected();}
  else if(['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(ev.key)&&selected.length){
    ev.preventDefault();checkpoint();const step=ev.shiftKey?1:0.2;
    current().filter(e=>!e.locked).forEach(e=>{if(ev.key==='ArrowLeft')e.x-=step;if(ev.key==='ArrowRight')e.x+=step;if(ev.key==='ArrowUp')e.y-=step;if(ev.key==='ArrowDown')e.y+=step;});render();
  }
});
function showState(s){
  if(['text','multi','group','page','variables','overflow'].includes(s)){
    if(s==='group'&&!elements.some(e=>e.type==='group')){
      const id=next++;elements.push({id,type:'group',name:'گروه عنوان',x:20,y:20,w:60,h:34,children:[2,3],visible:true});
    }
    selected=s==='page'?[]:s==='multi'?[2,3]:s==='group'?[elements.find(e=>e.type==='group').id]:[3];
    tab=s==='variables'?'variables':'layers';render();
    if(s==='overflow'){elements.find(e=>e.id===3).text='متن طولانی نمونه برای بررسی سرریز متن در کادر گواهی حضور';elements.find(e=>e.id===3).w=18;render();message('متن از کادر بیرون می‌زند. اندازه کادر یا قلم را اصلاح کنید.');}
    else message('وضعیت نمونه نمایش داده شد.');
  } else {
    const states={
      saving:['در حال ذخیره','<p>ذخیره در حال انجام است. تا پایان، تولید در دسترس نیست.</p>'],
      failure:['خطای ذخیره','<p>تغییرات در حافظه باقی مانده‌اند. اتصال را بررسی و دوباره تلاش کنید.</p>'],
      conflict:['تعارض نسخه','<p>نسخه دیگری روی سرور ذخیره شده است. نسخه سرور را بارگیری کنید، کار محلی را با نام جدید ذخیره کنید یا اینجا بمانید.</p>'],
      expired:['پایان نشست','<p>برای ادامه دوباره وارد شوید. تغییرات ذخیره‌نشده در حافظه حفظ می‌شوند.</p>']
    };
    const [title,body]=states[s];
    const acts=s==='conflict'?[['reload','بارگیری نسخه سرور'],['copy','ذخیره به‌عنوان سند جدید'],['stay','ماندن']]:s==='failure'?[['retry','تلاش دوباره']]:s==='expired'?[['login','ورود دوباره']]:[];
    modal(title,body,acts,choice=>message('انتخاب نمونه: '+title+' · '+choice));
  }
}
$('state').addEventListener('change',ev=>showState(ev.target.value));
render();
