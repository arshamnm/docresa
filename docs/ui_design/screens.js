const icons = {
  mark:'<path d="M5 3h10l4 4v14H5z"/><path d="M14 3v5h5M8 12h8M8 16h6"/>',
  docs:'<path d="M6 3h9l4 4v14H6z"/><path d="M14 3v5h5M9 12h7M9 16h7"/>',
  data:'<rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18M3 14h18M10 9v11"/>',
  history:'<circle cx="12" cy="12" r="9"/><path d="M12 7v5l4 2"/>',
  user:'<circle cx="12" cy="8" r="4"/><path d="M4 21c0-5 4-8 8-8s8 3 8 8"/>',
  plus:'<path d="M12 5v14M5 12h14"/>',
  search:'<circle cx="10" cy="10" r="6"/><path d="m15 15 5 5"/>',
  more:'<circle cx="5" cy="12" r="1"/><circle cx="12" cy="12" r="1"/><circle cx="19" cy="12" r="1"/>',
  upload:'<path d="M12 16V3m-5 5 5-5 5 5M4 16v5h16v-5"/>',
  layers:'<path d="m3 8 9-5 9 5-9 5zM3 12l9 5 9-5M3 16l9 5 9-5"/>',
  text:'<path d="M4 5h16M12 5v15M8 20h8"/>'
};
function icon(name) {
  if(name==='mark')return '<img class="app-logo" src="logo.svg" alt="">';
  return '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true">'+icons[name]+'</svg>';
}
function brand() { return '<div class="brand"><img class="app-logo" src="logo.svg" alt="">داک‎‌رسا</div>'; }
function renderTop() { return '<div class="top">'+brand()+'<div class="account"><span>حساب کاربری</span><span class="avatar">م</span><span>مریم نیک‌روش</span></div></div>'; }
function side() {
  return '<div class="side">'+[['docs','سندها'],['data','مجموعه‌داده‌ها'],['history','تاریخچه تولید'],['user','حساب کاربری']].map(([i,t],n)=>'<button class="'+(n===0?'active':'')+'">'+icon(i)+t+'</button>').join('')+'</div>';
}
function workspace() {
  const docs=[['گواهی حضور در کارگاه','۲۱ آذر ۱۴۰۵'],['دعوت‌نامه نشست پژوهشی','۱۹ آذر ۱۴۰۵'],['بلیط رویداد زمستانی','۱۵ آذر ۱۴۰۵']];
  return renderTop()+'<div class="workspace">'+side()+'<div class="content"><div class="heading"><div><h2>سندهای من</h2><p class="muted">طراحی‌های ذخیره‌شده در فضای شخصی</p></div><div class="actions"><button>'+icon('upload')+'درون‌ریزی</button><button class="primary">'+icon('plus')+'سند جدید</button></div></div><div class="toolbar"><label class="muted" for="search">جست‌وجوی عنوان</label><input id="search" placeholder="نام سند"></div><div class="table"><div class="row head"><span>عنوان سند</span><span>آخرین تغییر</span><span>عملیات</span></div>'+docs.map(([t,d])=>'<div class="row"><div class="docname"><span class="docicon">'+icon('docs')+'</span><span>'+t+'</span></div><span class="muted">'+d+'</span><button class="iconbtn" aria-label="عملیات '+t+'">'+icon('more')+'</button></div>').join('')+'</div></div></div>';
}
function artwork() {
  return '<div class="art"><svg viewBox="0 0 400 283" preserveAspectRatio="none" aria-hidden="true"><rect x="12" y="12" width="376" height="259" fill="none" stroke="#947a40" stroke-width="1.5"/><rect x="18" y="18" width="364" height="247" fill="none" stroke="#b5a276"/><path d="M18 60 60 18H18zM382 223 340 265h42z" fill="#254f60"/><path d="M18 72 72 18M382 211l-54 54" stroke="#947a40" stroke-width="2"/></svg><div class="arttext"><small>مرکز آموزش نمونه</small><strong>گواهی حضور</strong><small>مریم نیک‌روش</small><br><small><bdi dir="ltr">ID: 00123</bdi></small></div></div>';
}
function editor() {
  return '<div class="top"><div class="brand">'+icon('mark')+'گواهی حضور در کارگاه</div><div class="actions"><span class="muted">ذخیره شده</span><button>ذخیره</button><button class="primary">تولید</button></div></div><div class="editor"><aside class="panel"><h4>'+icon('layers')+' لایه‌ها</h4><div class="layer">'+icon('text')+' عنوان</div><div class="layer selected">'+icon('text')+' نام شرکت‌کننده</div><div class="layer">'+icon('docs')+' قاب</div></aside><div class="stage">'+artwork()+'<span class="muted">نمای صفحه · ۱۰۰٪</span></div><aside class="panel"><h4>ویژگی‌های متن</h4><label>محتوا<input value="نام شرکت‌کننده" readonly></label><label>اندازه قلم<input value="۲۴" readonly></label><label>جهت متن<select><option>راست به چپ</option></select></label></aside></div>';
}
function empty() {
  return '<div class="empty"><span class="docicon">'+icon('docs')+'</span><h3>هنوز سندی ندارید</h3><p class="muted">برای شروع یک سند بسازید یا طرحی را درون‌ریزی کنید.</p><button class="primary">'+icon('plus')+'سند جدید</button></div>';
}
const directions=[
  {id:'a',name:'الف · بایگانی روشن',note:'سطوح روشن و آبی نفتی، با مسیرهای ثابت در کنار فضای کار.'},
  {id:'b',name:'ب · میز طراحی',note:'ناوبری افقی و رنگ کاغذی گرم، با تأکید کهربایی.'},
  {id:'c',name:'ج · دفتر دقیق',note:'سربرگ تیره و خطوط فشرده، با تأکید نیلی برای ابزارهای دقیق.'}
];
function frame(label,route,body) {
  return '<figure class="frame"><figcaption class="frame-cap">'+label+'</figcaption><div class="shell"><div class="browser"><span class="dots"><i></i><i></i><i></i></span><span class="address">'+route+'</span></div>'+body+'</div></figure>';
}
document.getElementById('mount').innerHTML=directions.map(d=>'<section id="'+d.id+'" class="direction v-'+d.id+'"><div class="direction-head"><div><h2>'+d.name+'</h2><p>'+d.note+'</p></div><span>مسیر '+d.id.toUpperCase()+'</span></div>'+frame('فضای کار · سندها','/workspace',workspace().replaceAll('search','search-'+d.id))+frame('ویرایشگر · متن انتخاب‌شده','/workspace/documents/…/edit',editor())+frame('وضعیت خالی · سندها','/workspace',empty())+'</section>').join('');

