const $=id=>document.getElementById(id);
const esc=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[c]);
const views=[
  ['V01','آغاز','/', ['عادی','بررسی نشست']],
  ['V02','ورود','/login',['عادی','خطای ورود','محدودیت تلاش','در انتظار تأیید']],
  ['V03','ثبت‌نام و تأیید','/signup · /confirm-email',['ثبت‌نام','بررسی ایمیل','تأیید موفق','پیوند نامعتبر','ثبت‌نام غیرفعال']],
  ['V04','بازیابی','/forgot-password · /reset-password',['درخواست','ایمیل ارسال شد','بازنشانی','پیوند منقضی','موفق','غیرفعال']],
  ['V05','سندها','/workspace',['پرشده','خالی','بدون نتیجه','بارگیری','خطا','حذف','محدودیت']],
  ['V06','سند خالی','/workspace/documents/new',['عادی','اندازه نامعتبر']],
  ['V07','درون‌ریزی طرح','/workspace/imports/new · /workspace/imports/[importId]',['بارگذاری','در حال بررسی','سازگار','هشدار','ناسازگار','تأیید تخت‌سازی','لغو']],
  ['V08','ویرایشگر','/workspace/documents/[documentId]/edit',['متن','چند انتخاب','گروه','صفحه','متغیرها','خطای ذخیره','تعارض']],
  ['V09','مجموعه‌داده‌ها','/workspace/datasets',['پرشده','خالی','بدون نتیجه','خطا']],
  ['V10','ویرایش داده','/workspace/datasets/[datasetId]',['جدول','جدول خالی','چسباندن','انتخاب برگه','سرستون تکراری','فرمول','تعارض']],
  ['V11','تنظیم تولید','/workspace/documents/[documentId]/generate',['انتخاب داده','نگاشت','اعتبارسنجی','پیش‌نمایش','قالب خروجی','بازبینی','خطای الزامی','محدودیت تولید']],
  ['V12','تاریخچه تولید','/workspace/batches',['پرشده','خالی','خطا']],
  ['V13','جزئیات تولید','/workspace/batches/[batchId]',['در صف','در حال پردازش','درخواست لغو','کامل','ناقص','ناموفق','لغوشده','منقضی','خطای اتصال']],
  ['V14','حساب کاربری','/workspace/account',['حساب','تغییر گذرواژه','حذف حساب']],
  ['V15','اطلاعیه‌ها و خطاها','/privacy · /acceptable-use',['حریم خصوصی','استفاده مجاز','یافت نشد','نشست پایان یافت','در دسترس نیست']]
];
const icons={
 docs:'<path d="M6 3h9l4 4v14H6zM14 3v5h5M9 12h7M9 16h7"/>',
 data:'<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18M3 14h18M10 9v11"/>',
 history:'<circle cx="12" cy="12" r="9"/><path d="M12 7v5l4 3"/>',
 user:'<circle cx="12" cy="8" r="4"/><path d="M4 21c0-6 4-8 8-8s8 2 8 8"/>',
 mark:'<path d="M5 3h10l4 4v14H5zM14 3v5h5M8 12h8M8 16h6"/>'
};
const icon=k=>'<svg class="icon" viewBox="0 0 24 24" aria-hidden="true">'+icons[k]+'</svg>';
const brand='<div class="brand"><img class="app-logo" src="logo.svg" alt="">داک‎‌رسا</div>';
const go=(id,t,primary=false)=>'<button data-go="'+id+'" class="'+(primary?'primary':'')+'">'+t+'</button>';
const act=(t,desc,primary=false)=>'<button class="'+(primary?'primary':'')+'" data-note="'+esc(desc||t)+'">'+t+'</button>';
const field=(t,v='',type='text')=>'<label>'+t+'<input type="'+type+'" value="'+esc(v)+'"></label>';
const select=(t,items)=>'<label>'+t+'<select>'+items.map(x=>'<option>'+esc(x)+'</option>').join('')+'</select></label>';
const form=(body,actions='')=>'<div class="form">'+body+'<div class="actions">'+actions+'</div></div>';
const note=(s,error=false)=>'<div class="notice '+(error?'error':'')+'" role="status">'+s+'</div>';
const title=(t,sub='')=>'<div class="heading"><div><h2>'+t+'</h2><p class="muted">'+sub+'</p></div></div>';
const table=(heads,rows)=>'<table class="data-grid"><thead><tr>'+heads.map(h=>'<th>'+h+'</th>').join('')+'</tr></thead><tbody>'+rows.map(r=>'<tr>'+r.map(c=>'<td>'+c+'</td>').join('')+'</tr>').join('')+'</tbody></table>';
const tiles=items=>'<div class="card-grid">'+items.map(([a,b])=>'<div class="tile"><small>'+a+'</small><strong>'+b+'</strong></div>').join('')+'</div>';
const empty=(s,action='')=>'<div class="empty"><span class="docicon">'+icon('docs')+'</span><h3>'+s+'</h3>'+action+'</div>';
const nav=[['V05','docs','سندها'],['V09','data','مجموعه‌داده‌ها'],['V12','history','تاریخچه تولید'],['V14','user','حساب کاربری']];
function workspace(id,body){
  return '<div class="shell"><div class="top">'+brand+'<div class="account"><span class="avatar">م</span>مریم نیک‌روش</div></div><div class="workspace"><nav class="side">'+nav.map(([v,i,t])=>'<a class="'+(id===v?'active':'')+'" href="#'+v+'" data-go="'+v+'">'+icon(i)+t+'</a>').join('')+'</nav><div class="content">'+body+'</div></div></div>';
}
function publicPage(body){return '<div class="shell"><div class="top">'+brand+go('V02','ورود')+'</div><div class="content">'+body+'</div></div>';}
function render(id,state){
  if(id==='V01')return '<div class="shell landing"><div>'+brand+go('V02','شروع طراحی',true)+(state!=='عادی'?note('در حال بررسی نشست…'):'')+'</div></div>';
  if(id==='V02')return publicPage(title('ورود به حساب')+(state==='عادی'?'':note('ورود انجام نشد. اطلاعات یا وضعیت تأیید حساب را بررسی کنید.',true))+form(field('ایمیل','maryam@example.com','email')+field('گذرواژه','','password'),go('V05','ورود',true)+go('V03','ثبت‌نام')+go('V04','فراموشی گذرواژه')));
  if(id==='V03'){
    if(state!=='ثبت‌نام')return publicPage(title(state)+note(state==='بررسی ایمیل'?'اگر نشانی معتبر باشد، پیوند تأیید ارسال می‌شود.':'وضعیت تأیید حساب را بررسی کنید.',state==='پیوند نامعتبر')+go('V02','بازگشت به ورود'));
    return publicPage(title('ساخت حساب')+form(field('نام نمایشی')+field('ایمیل','','email')+field('گذرواژه','','password')+field('تکرار گذرواژه','','password'),act('ثبت‌نام','ثبت‌نام پس از اعتبارسنجی و طبق تنظیمات سرور انجام می‌شود.',true)+go('V15','اطلاعیه‌ها')));
  }
  if(id==='V04')return publicPage(title('بازیابی گذرواژه')+(state==='درخواست'?form(field('ایمیل','','email'),act('ارسال پیوند','درخواست بازیابی با پاسخ عمومی انجام می‌شود.',true)):state==='بازنشانی'?form(field('گذرواژه جدید','','password')+field('تکرار گذرواژه','','password'),act('بازنشانی','نشست‌های قبلی پس از بازنشانی باطل می‌شوند.',true)):note(state,state==='پیوند منقضی'))+go('V02','بازگشت به ورود'));
  if(id==='V05'){
    let body='<div class="workspace-heading"><div><h2>سندهای من</h2><p class="muted">طراحی‌های ذخیره‌شده در فضای شخصی</p></div><div class="actions">'+go('V07','درون‌ریزی')+go('V06','+ سند جدید',true)+'</div></div>';
    if(state==='خالی')body+=empty('هنوز سندی ندارید',go('V06','ساخت سند',true));
    else if(['خطا','بارگیری','بدون نتیجه','محدودیت'].includes(state))body+=note(state,state==='خطا');
    else body+='<div class="search-field"><svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><circle cx="10" cy="10" r="6"/><path d="m15 15 5 5"/></svg><input id="doc-search" placeholder="جست‌وجوی عنوان سند" aria-label="جست‌وجوی عنوان سند"></div><div class="document-list"><div class="document-row list-head"><span>عنوان سند</span><span>آخرین تغییر</span><span></span></div>'+
      [['گواهی حضور در کارگاه','۲۱ آذر ۱۴۰۵'],['دعوت‌نامه نشست پژوهشی','۱۹ آذر ۱۴۰۵'],['بلیط رویداد زمستانی','۱۵ آذر ۱۴۰۵']].map(([name,date])=>'<div class="document-row" data-document><button class="document-open" data-go="V08"><span class="document-icon">'+icon('docs')+'</span>'+name+'</button><span class="document-date">'+date+'</span><button class="more-button" data-menu="'+esc(name)+'" aria-label="عملیات '+esc(name)+'">⋯</button></div>').join('')+'<p id="search-empty" class="search-empty" hidden>سندی با این عنوان پیدا نشد.</p></div>';
    if(state==='حذف')body+=note('حذف سند از فضای کار. تاریخچه تولید ممکن است نسخه ذخیره‌شده را نگه دارد.',true)+act('تأیید حذف');
    return workspace(id,body);
  }
  if(id==='V06')return workspace(id,title('سند خالی جدید')+(state==='اندازه نامعتبر'?note('عرض و ارتفاع باید در محدوده مجاز باشند.',true):'')+form(field('عنوان سند')+select('اندازه صفحه',['A4 افقی','A4 عمودی','A5 افقی','سفارشی'])+'<div class="field-grid">'+field('عرض (میلی‌متر)','۲۹۷')+field('ارتفاع (میلی‌متر)','۲۱۰')+'</div>'+select('پس‌زمینه',['شفاف','رنگ','تصویر']),go('V08','ساخت و ورود به ویرایشگر',true)+go('V05','انصراف')));
  if(id==='V07'){
    let b=title('درون‌ریزی طرح','PSD، ORA، SVG، PNG یا JPEG');
    if(state==='بارگذاری')b+=form(field('عنوان سند')+'<label>فایل طرح<input type="file"></label>'+select('کاربرد تصویر',['پس‌زمینه','عنصر تصویری']),act('شروع بررسی','فایل ابتدا بررسی و پاک‌سازی می‌شود.',true));
    else if(state==='در حال بررسی'||state==='لغو')b+=note(state)+act('درخواست لغو');
    else b+=tiles([['قالب منبع','PSD'],['نتیجه بررسی',state]])+note(state==='ناسازگار'?'لایه پشتیبانی‌نشده مانع ثبت است.':state==='هشدار'?'برخی لایه‌ها به تصویر تبدیل می‌شوند.':'گزارش لایه‌ها آماده بررسی است.',state==='ناسازگار')+table(['لایه','نتیجه'],[['عنوان','متن قابل ویرایش'],['قاب','تصویر']])+(state==='هشدار'?'<label><input type="checkbox"> هشدارها را خواندم</label>':'')+(state==='تأیید تخت‌سازی'?note('نسخه تخت، لایه‌های قابل ویرایش ندارد.',true):'')+(state==='ناسازگار'?'<button disabled>ثبت سند</button>':go('V08','ثبت به‌عنوان سند جدید',true));
    return workspace(id,b+go('V05','انصراف'));
  }
  if(id==='V08')return workspace(id,title('ویرایشگر سند',state)+'<a class="editor-link" href="editor.html">باز کردن محیط کامل ویرایش</a>');
  if(id==='V09'){
    let b=title('مجموعه‌داده‌ها','داده‌های مستقل و قابل استفاده مجدد')+go('V10','مجموعه‌داده جدید',true)+act('درون‌ریزی CSV / XLSX','فایل و برگه را در مرحله بررسی انتخاب کنید.');
    b+=state==='خالی'?empty('مجموعه‌داده‌ای ندارید'):state==='خطا'?note('دریافت داده ناموفق بود. دوباره تلاش کنید.',true):state==='بدون نتیجه'?note('عنوانی یافت نشد.'):table(['نام','ردیف','ستون','تغییر'],[['شرکت‌کنندگان کارگاه','۲۴','۳','۲۰ آذر ۱۴۰۵']])+go('V10','باز کردن');
    return workspace(id,b);
  }
  if(id==='V10'){
    let b=title('شرکت‌کنندگان کارگاه',state)+ '<div class="actions">'+act('افزودن ردیف')+act('افزودن ستون')+act('درون‌ریزی')+act('ذخیره','ذخیره داده پس از اعتبارسنجی انجام می‌شود.',true)+'</div>';
    if(['انتخاب برگه','سرستون تکراری','فرمول','تعارض'].includes(state))b+=note(({ 'انتخاب برگه':'برگه مورد نظر را انتخاب کنید.','سرستون تکراری':'سرستون‌های تکراری را اصلاح کنید.','فرمول':'سلول فرمول پشتیبانی نمی‌شود. مقادیر را جای‌گذاری و دوباره بارگذاری کنید.','تعارض':'نسخه دیگری ذخیره شده است. کار محلی حفظ شده است.'})[state],true);
    if(state==='انتخاب برگه')b+=form(select('برگه',['شرکت‌کنندگان','برگه دوم']),act('بررسی'));
    b+=table(['ردیف','نام شرکت‌کننده','کد شرکت‌کننده'],state==='جدول خالی'?[]:[['۱','<input aria-label="نام ردیف یک" value="مریم نیک‌روش">','<input aria-label="کد ردیف یک" dir="ltr" value="00123">'],['۲','آرمان بهشتی','00124']]);
    return workspace(id,b+act('واگرد تغییرات'));
  }
  if(id==='V11'){
    let b=title('تنظیم تولید','گواهی حضور در کارگاه · نسخه ذخیره‌شده')+'<p class="step">'+state+'</p>';
    if(state==='انتخاب داده')b+=form(select('مجموعه‌داده',['شرکت‌کنندگان کارگاه','انتخاب مجموعه‌داده']),go('V09','کتابخانه داده')+act('ادامه','پس از انتخاب نسخه ذخیره‌شده، نگاشت بررسی می‌شود.',true));
    else if(state==='نگاشت'||state==='خطای الزامی')b+=table(['متغیر','کلید','ستون یا پیش‌فرض','وضعیت'],[['نام شرکت‌کننده','<bdi>participant_name</bdi>','<select aria-label="ستون داده"><option>نام شرکت‌کننده</option><option>مقدار پیش‌فرض</option></select>',state==='نگاشت'?'تطبیق یافته':'مقدار الزامی ندارد']]);
    else if(state==='پیش‌نمایش')b+='<div class="art"><div class="arttext"><small>مرکز آموزش نمونه</small><strong>گواهی حضور</strong><span>مریم نیک‌روش</span><br><small><bdi>00123</bdi></small></div></div>'+tiles([['ردیف اصلی','۱'],['نام','مریم نیک‌روش']])+act('ردیف بعد');
    else if(state==='قالب خروجی')b+=form(select('قالب',['PDF','PNG','JPEG'])+select('وضوح',['۱۵۰ DPI','۳۰۰ DPI'])+select('نام فایل',['شماره ردیف','کد شرکت‌کننده']),act('بازبینی'));
    else b+=note(state,state==='محدودیت تولید')+tiles([['ردیف انتخاب‌شده','۲۴'],['نسخه داده','۱'],['قالب','PDF']]);
    return workspace(id,b+act('اعتبارسنجی همه ردیف‌ها')+go('V13','ارسال برای تولید',true));
  }
  if(id==='V12')return workspace(id,title('تاریخچه تولید')+(state==='خالی'?empty('تولیدی ثبت نشده'):state==='خطا'?note('دریافت تاریخچه ناموفق بود.',true):table(['سند','داده','وضعیت','قالب'],[['گواهی حضور','شرکت‌کنندگان کارگاه','کامل','PDF']])+go('V13','جزئیات')));
  if(id==='V13'){
    const info={
      'در صف':['در صف پردازش','۰','۰','۲۴','درخواست ثبت شده و منتظر پردازش است.'],
      'در حال پردازش':['در حال پردازش','۱۲','۰','۱۲','پیشرفت از سرور دریافت می‌شود.'],
      'درخواست لغو':['لغو درخواست شد','۱۲','۰','۱۲','تا توقف پردازشگر، وضعیت در حال پردازش باقی می‌ماند.'],
      'کامل':['کامل','۲۴','۰','۰','فایل ZIP خصوصی تا پایان زمان اعتبار قابل دریافت است.'],
      'ناقص':['ناقص','۲۲','۲','۰','فایل ZIP شامل خروجی‌های موفق و گزارش خطا است.'],
      'ناموفق':['ناموفق','۰','۲۴','۰','فایل قابل دانلود وجود ندارد. جزئیات ردیف‌ها را بررسی کنید.'],
      'لغوشده':['لغوشده','۰','۰','۰','پردازش متوقف شده و فایل قابل دانلود وجود ندارد.'],
      'منقضی':['کامل','۲۴','۰','۰','مهلت دریافت ZIP پایان یافته است. تنظیمات برای بازبینی باقی می‌مانند.'],
      'خطای اتصال':['آخرین وضعیت: در حال پردازش','۱۲','۰','۱۲','به‌روزرسانی وضعیت ممکن نیست. پردازش ممکن است ادامه داشته باشد.']
    }[state];
    return workspace(id,title('جزئیات تولید',info[0])+tiles([['درخواست','۲۴'],['موفق',info[1]],['ناموفق',info[2]],['در انتظار',info[3]]])+note(info[4],state==='ناموفق'||state==='خطای اتصال')+
      (state==='کامل'||state==='ناقص'?act('دانلود ZIP','دانلود فقط برای فایل خصوصی موجود و منقضی‌نشده فعال است.',true):'')+
      (['در صف','در حال پردازش'].includes(state)?act('درخواست لغو'):go('V11','بازبینی تولید دوباره')));
  }
  if(id==='V14')return workspace(id,title('حساب کاربری',state)+form(state==='تغییر گذرواژه'?field('گذرواژه فعلی','','password')+field('گذرواژه جدید','','password'):state==='حذف حساب'?note('دسترسی قطع و حذف داده خصوصی زمان‌بندی می‌شود.',true)+field('تأیید با گذرواژه','','password'):field('ایمیل','maryam@example.com','email')+field('نام نمایشی','مریم نیک‌روش'),act('ثبت تغییرات','تغییرات پس از تأیید سرور اعمال می‌شوند.',true)+act('خروج')+act('حذف حساب')));
  return publicPage(title(state)+note('برای ادامه به مسیر امن بازگردید یا دوباره وارد شوید.')+go('V05','فضای کار'));
}
let active='V05';
$('view').innerHTML=views.map(([id,t])=>'<option value="'+id+'">'+id+' · '+t+'</option>').join('');
function showView(id){
  active=views.some(v=>v[0]===id)?id:'V05';$('view').value=active;
  const v=views.find(x=>x[0]===active);
  $('variant').innerHTML=v[3].map(s=>'<option>'+s+'</option>').join('');paint();
}
function paint(){const v=views.find(x=>x[0]===active);$('sample').dataset.view=active;$('sample').innerHTML='<p class="muted" dir="ltr">'+v[2]+'</p>'+render(active,$('variant').value);}
$('view').addEventListener('change',e=>{const id=e.target.value;showView(id);location.hash=id;});
$('variant').addEventListener('change',paint);
window.addEventListener('hashchange',()=>showView(location.hash.slice(1)));
document.addEventListener('click',e=>{
  const b=e.target.closest('[data-go],[data-note],[data-menu]');if(!b)return;
  if(b.dataset.go){e.preventDefault();location.hash=b.dataset.go;if(active===b.dataset.go)showView(active);}
  else if(b.dataset.menu){$('sample-title').textContent=b.dataset.menu;$('sample-text').textContent='عملیات سند شامل تغییر نام، تکثیر و حذف با تأیید است.';$('sample-dialog').showModal();}
  else {$('sample-title').textContent='رفتار نمونه';$('sample-text').textContent=b.dataset.note;$('sample-dialog').showModal();}
});
document.addEventListener('input',e=>{
  if(e.target.id!=='doc-search')return;
  const q=e.target.value.trim();let found=0;
  document.querySelectorAll('[data-document]').forEach(row=>{row.hidden=!row.textContent.includes(q);if(!row.hidden)found++;});
  $('search-empty').hidden=found>0;
});
showView(location.hash.slice(1));
