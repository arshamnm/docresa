// Regenerate the bundled, editable document designs after changing the catalog.
const fs = require('node:fs');
const path = require('node:path');

const entries = [
  ['گواهی حضور', 'با سپاس از حضور ارزشمند شما', '#17657a'],
  ['گواهی پایان دوره', 'با موفقیت دوره را به پایان رسانده است', '#806124'],
  ['تقدیرنامه', 'با سپاس از تلاش و همکاری ارزشمند شما', '#6b4c83'],
  ['دعوت‌نامه رسمی', 'از شما برای حضور در این رویداد دعوت می‌شود', '#32664f'],
  ['رزومه شخصی', 'سوابق کاری و تحصیلی', '#314f76'],
  ['گزارش فعالیت', 'خلاصه فعالیت‌ها و دستاوردها', '#985439'],
  ['نامه اداری', 'با سلام و احترام', '#315d68'],
  ['گواهی همکاری', 'با سپاس از همکاری شما', '#68558a'],
  ['دعوت‌نامه همایش', 'زمان و مکان برگزاری', '#1d667e'],
  ['گزارش ماهانه', 'مرور عملکرد ماهانه', '#426844'],
  ['گواهی مهارت', 'مهارت‌های کسب‌شده', '#8d642f'],
  ['نامه معرفی', 'بدین وسیله معرفی می‌شود', '#4a527e'],
  ['رزومه پژوهشی', 'سوابق پژوهشی و آثار', '#37696b'],
  ['برنامه جلسه', 'دستور جلسه و زمان‌بندی', '#8a475d'],
  ['گزارش پروژه', 'وضعیت و پیشرفت پروژه', '#345d89'],
  ['تقدیر از مدرس', 'با سپاس از آموزش ارزشمند شما', '#795b31'],
  ['دعوت‌نامه جشن', 'منتظر دیدار شما هستیم', '#875177'],
  ['فرم ثبت‌نام', 'اطلاعات شرکت‌کننده', '#25665d'],
  ['گواهی شرکت در کارگاه', 'با موفقیت در کارگاه شرکت کرده است', '#585a94'],
  ['گزارش پژوهشی', 'یافته‌ها و نتیجه‌گیری', '#496c35'],
  ['نامه همکاری', 'با سلام و احترام', '#775745'],
  ['برنامه آموزشی', 'سرفصل‌ها و زمان‌بندی', '#326b82'],
  ['گواهی دستاورد', 'به پاس دستاورد ارزشمند شما', '#8b542c'],
  ['خلاصه پروژه', 'اهداف و گام‌های بعدی', '#505d78'],
];
const templates = entries.map(([title, subtitle, accent], index) => {
  let sequence = 0;
  const id = () => `00000000-0000-4000-a000-${String(index * 100 + ++sequence).padStart(12, '0')}`;
  const base = (name, x, y, width, height) => ({
    id: id(), name, visible: true, locked: false, opacity: 1, width, height, transform: [1, 0, 0, 1, x, y]
  });
  const text = (value, x, y, width, height, size, color, weight, alignment = 'center') => ({
    kind: 'text', ...base(value, x, y, width, height), segments: [{ kind: 'literal', text: value }],
    fontId: 'vazirmatn', fontSize: size, fontWeight: weight, color, alignment,
    direction: 'rtl', lineHeight: 1.35, wrap: 'word', overflow: 'clip'
  });
  const bar = (x, y, width, height) => ({
    kind: 'rectangle', ...base('نوار رنگی', x, y, width, height), fill: accent, stroke: null, strokeWidth: 0, cornerRadius: 0
  });
  const certificate = /گواهی|تقدیر/.test(title);
  const invitation = /دعوت/.test(title);
  const resume = /رزومه/.test(title);
  const letter = /نامه/.test(title);
  const form = /فرم|جلسه|آموزشی/.test(title);
  let elements;
  if (certificate || invitation) {
    elements = [
      bar(40, 40, 714, 8),
      ...(index % 2 ? [bar(40, 48, 12, 180), bar(742, 48, 12, 180)] : []),
      text(title, 64, 200, 666, 72, 38, accent, 700),
      text(subtitle, 64, 300, 666, 64, 23, '#263543', 400),
      text(invitation ? 'نام مهمان' : 'نام و نام خانوادگی', 64, 420, 666, 64, 30, '#263543', 700),
      bar(100, 520, 594, 2),
      text(invitation ? 'تاریخ، ساعت و محل رویداد' : 'توضیحات گواهی را در این قسمت وارد کنید.', 64, 590, 666, 100, 22, '#526671', 400),
      text('تاریخ                         امضا', 64, 950, 666, 50, 20, accent, 400, 'end'),
      bar(40, 1075, 714, 5)
    ];
  } else {
    const sections = resume ? ['اطلاعات تماس', 'سوابق کاری', 'تحصیلات', 'مهارت‌ها']
      : letter ? ['گیرنده و موضوع', 'متن نامه', 'با احترام']
      : form ? ['عنوان و مشخصات', 'جزئیات', 'یادداشت‌ها', 'تأیید']
      : ['خلاصه', 'جزئیات', 'نتیجه‌گیری', 'گام‌های بعدی'];
    elements = [
      bar(40, 40, 714, 12),
      ...(resume ? [bar(738, 52, 16, 970)] : []),
      text(title, 64, 82, 666, 66, 36, accent, 700, 'start'),
      text(subtitle, 64, 155, 666, 55, 22, '#526671', 400, 'start'),
      ...sections.flatMap((section, n) => [
        text(section, 64, 245 + n * 185, 666, 45, 25, accent, 700, 'start'),
        bar(64, 295 + n * 185, 666, 2),
        text('متن این بخش را وارد کنید.', 64, 315 + n * 185, 666, 90, 21, '#263543', 400, 'start')
      ]),
      bar(40, 1075, 714, 5)
    ];
  }
  return {
    id: `template-${String(index + 1).padStart(2, '0')}`, title,
    design: { schemaVersion: 1, page: { width: 794, height: 1123, unit: 'px', background: { kind: 'color', color: '#ffffff' } }, elements, variables: [], guides: [] }
  };
});
fs.writeFileSync(path.resolve(__dirname, '../config/document-templates.json'), '[\n' + templates.map(item => '  ' + JSON.stringify(item)).join(',\n') + '\n]\n');
