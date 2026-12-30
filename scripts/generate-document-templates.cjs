// Generate the bundled catalog. Every illustration is made of editable shapes.
const fs = require('node:fs');
const path = require('node:path');

const entries = [
  ['گواهی حضور', 'certificate', 0],
  ['گواهی پایان دوره', 'certificate', 1],
  ['تشویق نامه', 'award', 2],
  ['کارت دعوت', 'invitation', 3],
  ['بلیط رویداد', 'ticket', 0],
  ['گواهی دستاورد', 'award', 1],
  ['کارت دعوت جشن', 'invitation', 2],
  ['بلیط کنسرت', 'ticket', 3],
  ['رزومه شخصی', 'resume', 0],
  ['گزارش فعالیت', 'report', 1],
  ['نامه اداری', 'letter', 0],
  ['گواهی همکاری', 'certificate', 3],
  ['دعوت‌نامه همایش', 'invitation', 0],
  ['گزارش ماهانه', 'report', 3],
  ['گواهی مهارت', 'certificate', 2],
  ['نامه معرفی', 'letter', 2],
  ['رزومه پژوهشی', 'resume', 3],
  ['برنامه جلسه', 'form', 2],
  ['گزارش پروژه', 'report', 0],
  ['تقدیر از مدرس', 'award', 0],
  ['دعوت‌نامه جشن', 'invitation', 1],
  ['فرم ثبت‌نام', 'form', 3],
  ['گواهی شرکت در کارگاه', 'certificate', 1],
  ['گزارش پژوهشی', 'report', 2],
  ['نامه همکاری', 'letter', 3],
  ['برنامه آموزشی', 'form', 1],
  ['خلاصه پروژه', 'report', 2],
  ['تقدیرنامه', 'award', 2],
  ['دعوت‌نامه رسمی', 'invitation', 3],
];

// Preserve catalog IDs for designs that already shipped.
const catalogIds = [
  1, 2, 25, 26, 27, 23, 28, 29, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
  16, 17, 18, 19, 20, 21, 22, 24, 3, 4,
];

const palettes = [
  { dark: '#123b49', mid: '#216779', accent: '#bd9250', paper: '#fffaf0', ink: '#193a46', soft: '#e8d4a8' },
  { dark: '#283453', mid: '#465c87', accent: '#b18a48', paper: '#fcf8ed', ink: '#293653', soft: '#ded3af' },
  { dark: '#592d47', mid: '#864964', accent: '#c19a62', paper: '#fff6f2', ink: '#512d40', soft: '#e8c8b8' },
  { dark: '#214b3d', mid: '#39745d', accent: '#b19450', paper: '#f8faee', ink: '#25483a', soft: '#d9dbad' },
];

const templates = entries.map(([title, kind, palette], index) => {
  const p = palettes[palette];
  let sequence = 0;
  const elements = [];
  const base = (name, x, y, width, height, angle = 0) => {
    const a = angle * Math.PI / 180, c = Math.cos(a), s = Math.sin(a);
    return {
      id: '00000000-0000-4000-a000-' + String(index * 1000 + ++sequence).padStart(12, '0'),
      name, visible: true, locked: false, opacity: 1, width, height,
      transform: angle
        ? [c, s, -s, c, x + width / 2 - c * width / 2 + s * height / 2, y + height / 2 - s * width / 2 - c * height / 2]
        : [1, 0, 0, 1, x, y],
    };
  };
  const rect = (x, y, w, h, fill, angle = 0) => elements.push({
    kind: 'rectangle', ...base('نقش هندسی', x, y, w, h, angle),
    fill, stroke: null, strokeWidth: 0, cornerRadius: 0,
  });
  const oval = (x, y, w, h, fill, angle = 0) => elements.push({
    kind: 'ellipse', ...base('نقش تزیینی', x, y, w, h, angle), fill, stroke: null, strokeWidth: 0,
  });
  const ring = (x, y, w, h, color, angle = 0) => elements.push({
    kind: 'ellipse', ...base('خط تزیینی', x, y, w, h, angle),
    fill: null, stroke: color, strokeWidth: 1.5,
  });
  const text = (value, x, y, w, h, size, color = p.ink, weight = 400, alignment = 'center') => elements.push({
    kind: 'text', ...base(value, x, y, w, h), segments: [{ kind: 'literal', text: value }],
    fontId: 'vazirmatn', fontSize: size, fontWeight: weight, color, alignment,
    direction: 'rtl', lineHeight: 1.35, wrap: 'word', overflow: 'clip',
  });
  const frame = (x, y, w, h, t, color) => {
    rect(x, y, w, t, color); rect(x, y + h - t, w, t, color);
    rect(x, y + t, t, h - 2 * t, color); rect(x + w - t, y + t, t, h - 2 * t, color);
  };
  const rosette = (x, y, r) => {
    ring(x - r, y - r, 2 * r, 2 * r, p.accent);
    for (let n = 0; n < 6; n++) {
      ring(x - r * .92, y - r * .38, r * 1.84, r * .76, p.accent, n * 30);
    }
    for (let n = 0; n < 12; n++) {
      const a = n * Math.PI / 6;
      oval(x + Math.cos(a) * r * .57 - r * .83 / 2, y + Math.sin(a) * r * .57 - r * .28 / 2, r * .83, r * .28, p.accent, n * 30);
    }
    oval(x - r * .35, y - r * .35, r * .7, r * .7, p.dark);
    oval(x - r * .19, y - r * .19, r * .38, r * .38, p.soft);
  };
  const sprig = (x, y, sx, sy) => {
    for (let n = 0; n < 6; n++) {
      const cx = x + sx * n * 12, cy = y + sy * n * 12;
      rect(cx - 9, cy - 1, 23, 2, p.accent, sx * sy * 45);
      oval(cx + sx * 5 - 13, cy - sy * 8 - 4, 26, 8, p.accent, -sx * sy * 35);
      oval(cx - sx * 8 - 13, cy + sy * 5 - 4, 26, 8, p.soft, sx * sy * 80);
    }
  };
  const divider = (y, x = 245, w = 304) => {
    rect(x, y, w, 2, p.accent);
    rect(390.5, y - 5.5, 13, 13, p.accent, 45);
  };
  let width = 794, height = 1123, background = p.paper;

  if (kind === 'certificate' && (palette === 1 || palette === 3)) {
    // Contemporary certificate with a tessellated header and offset signature block.
    rect(0, 0, 794, 245, p.dark);
    rect(0, 238, 794, 7, p.accent);
    for (let row = 0; row < 4; row++) {
      for (let col = 0; col < 5 - row; col++) {
        const x = 625 + col * 33 + row * 16, y = 15 + row * 33;
        rect(x, y, 20, 20, row % 2 ? p.accent : p.mid, 45);
        rect(794 - x - 20, y, 20, 20, row % 2 ? p.accent : p.mid, 45);
      }
    }
    text('نشان سازمان', 247, 26, 300, 40, 19, p.soft, 700);
    text(title, 95, 90, 604, 83, 44, p.paper, 700);
    text('بدین‌وسیله گواهی می‌شود که', 95, 306, 604, 60, 25);
    text('نام و نام خانوادگی', 85, 391, 624, 75, 36, p.mid, 700);
    divider(492);
    text(title === 'گواهی پایان دوره' ? 'دوره آموزشی را با موفقیت به پایان رسانده است.'
      : 'در برنامه آموزشی زیر شرکت کرده است.', 110, 542, 574, 86, 24);
    text('نام دوره، تاریخ و مدت آموزش', 110, 638, 574, 55, 25, p.mid, 700);
    rosette(625, 830, 59);
    rect(100, 946, 230, 2, p.accent);
    rect(440, 946, 254, 2, p.accent);
    text('تاریخ', 100, 960, 230, 40, 19, p.mid);
    text('امضا و مهر', 440, 960, 254, 40, 19, p.mid);
    rect(0, 1080, 794, 43, p.dark);
    rect(0, 1075, 794, 5, p.accent);
  } else if (kind === 'certificate' || kind === 'award') {
    frame(25, 25, 744, 1073, 4, p.dark);
    frame(37, 37, 720, 1049, 1, p.accent);
    for (let y = 150; y < 990; y += 28) {
      for (const x of [45, 749]) {
        rect(x - 3, y, 6, 6, p.accent, 45);
        oval(x - 2, y + 12, 4, 4, p.mid);
      }
    }
    for (let x = 160; x < 650; x += 28) {
      rect(x, 44, 6, 6, p.accent, 45);
      rect(x, 1074, 6, 6, p.accent, 45);
    }
    for (const [x, y, sx, sy] of [[55, 55, 1, 1], [739, 55, -1, 1], [55, 1068, 1, -1], [739, 1068, -1, -1]]) {
      sprig(x, y, sx, sy);
    }
    rect(300, 98, 194, 3, p.accent);
    text('نشان سازمان', 247, 112, 300, 42, 19, p.mid, 700);
    text(title, 85, 192, 624, 84, 48, p.dark, 700);
    divider(294);
    text(kind === 'award' ? 'به پاس تلاش و شایستگی ارزشمند' : 'بدین‌وسیله گواهی می‌شود که',
      95, 336, 604, 60, 25);
    text('نام و نام خانوادگی', 85, 420, 624, 75, 36, p.mid, 700);
    const statement = {
      'گواهی حضور': 'در برنامه زیر حضور داشته است.',
      'گواهی پایان دوره': 'دوره آموزشی زیر را با موفقیت به پایان رسانده است.',
      'گواهی همکاری': 'در اجرای برنامه زیر همکاری ارزشمندی داشته است.',
      'گواهی مهارت': 'مهارت‌های لازم در زمینه زیر را کسب کرده است.',
      'گواهی شرکت در کارگاه': 'در کارگاه آموزشی زیر شرکت کرده است.',
      'تشویق نامه': 'از شما برای کوشش و دستاوردهای ارزشمندتان سپاسگزاریم.',
      'گواهی دستاورد': 'به پاس دستاورد ارزشمند شما در زمینه زیر.',
      'تقدیر از مدرس': 'از تلاش ارزشمند شما در آموزش و انتقال دانش سپاسگزاریم.',
      'تقدیرنامه': 'از تلاش و همکاری ارزشمند شما سپاسگزاریم.',
    };
    text(statement[title],
      110, 530, 574, 100, 24);
    text(title === 'گواهی حضور' ? 'عنوان رویداد و مدت حضور'
      : title === 'گواهی پایان دوره' ? 'نام دوره و تعداد ساعت'
      : 'عنوان برنامه یا دستاورد', 110, 650, 574, 55, 25, p.mid, 700);
    if (kind === 'award') {
      rect(371, 780, 20, 85, p.mid, -12);
      rect(422, 780, 20, 85, p.mid, 12);
      rosette(397, 774, 47);
    } else rosette(397, 797, 41);
    rect(105, 954, 220, 2, p.accent);
    rect(469, 954, 220, 2, p.accent);
    text('امضا و مهر', 105, 967, 220, 40, 19, p.mid);
    text('تاریخ', 469, 967, 220, 40, 19, p.mid);
  } else if (kind === 'invitation' && palette === 2) {
    // Celebration stationery with scattered confetti and a floral medallion.
    frame(25, 25, 744, 1073, 3, p.mid);
    for (let n = 0; n < 30; n++) {
      const x = 54 + (n * 47 % 685), y = 57 + (n * 29 % 109);
      rect(x, y, 6 + n % 4, 12, n % 2 ? p.accent : p.mid, n * 23);
      rect(794 - x, 1100 - y, 6 + n % 4, 12, n % 2 ? p.accent : p.mid, n * 23);
    }
    rosette(397, 230, 50);
    text(title, 90, 306, 614, 75, 43, p.dark, 700);
    text('از شما دعوت می‌کنیم', 100, 406, 594, 60, 28);
    text('نام رویداد', 85, 487, 624, 79, 41, p.mid, 700);
    divider(600);
    text('نام مهمان', 100, 650, 594, 55, 26, p.dark, 700);
    text('تاریخ و ساعت', 100, 750, 594, 48, 24, p.mid, 700);
    text('نشانی محل برگزاری', 100, 815, 594, 56, 23);
    text('منتظر دیدار شما هستیم', 100, 936, 594, 48, 21, p.mid);
  } else if (kind === 'invitation') {
    background = p.dark;
    frame(26, 26, 742, 1071, 2, p.accent);
    frame(39, 39, 716, 1045, 1, p.soft);
    // Layered arch and botanical corners frame the invitation.
    oval(207, 80, 380, 380, p.accent);
    oval(210, 83, 374, 374, p.dark);
    oval(226, 99, 342, 342, p.mid);
    ring(236, 109, 322, 322, p.accent);
    for (let n = 0; n < 36; n++) {
      const a = n * Math.PI / 18;
      oval(397 + Math.cos(a) * 153 - 2, 270 + Math.sin(a) * 153 - 2, 4, 4, p.soft);
    }
    sprig(74, 75, 1, 1); sprig(720, 75, -1, 1);
    sprig(74, 1048, 1, -1); sprig(720, 1048, -1, -1);
    rosette(397, 211, 43);
    text(title, 226, 270, 342, 65, 35, p.paper, 700);
    text('از شما دعوت می‌کنیم', 100, 447, 594, 60, 30, p.paper);
    text('نام رویداد', 85, 522, 624, 79, 43, p.soft, 700);
    divider(626);
    text('نام مهمان', 100, 671, 594, 55, 26, p.paper);
    text('تاریخ و ساعت', 100, 758, 594, 48, 24, p.soft, 700);
    text('نشانی محل برگزاری', 100, 821, 594, 56, 23, p.paper);
    text('منتظر دیدار شما هستیم', 100, 958, 594, 48, 21, p.soft);
  } else if (kind === 'ticket') {
    width = 1123; height = 794; background = p.paper;
    rect(28, 130, 1067, 530, p.dark);
    rect(28, 130, 260, 530, p.mid);
    frame(42, 144, 1039, 502, 2, p.accent);
    for (let x = 340; x < 1020; x += 18) {
      rect(x, 151, 5, 5, p.accent, 45);
      rect(x, 629, 5, 5, p.accent, 45);
    }
    for (let n = 0; n < 16; n++) oval(288, 153 + n * 32, 6, 6, p.soft);
    rosette(157, 224, 46);
    text('بلیط ورود', 53, 288, 208, 56, 30, p.paper, 700);
    text('شماره بلیط', 53, 390, 208, 40, 19, p.soft);
    text('۰۰۰۱۲۸', 53, 437, 208, 48, 27, p.paper, 700);
    for (let n = 0; n < 25; n++) {
      const w = [2, 4, 2, 6, 3][n % 5];
      rect(69 + n * 7, 530, w, 61, p.paper);
    }
    text(title, 330, 174, 708, 48, 23, p.soft, 700, 'start');
    text('نام رویداد', 330, 233, 708, 78, 43, p.paper, 700, 'start');
    rect(340, 328, 682, 2, p.accent);
    text('تاریخ و ساعت     |     محل برگزاری', 330, 356, 708, 58, 25, p.paper, 400, 'start');
    text('نام شرکت‌کننده', 330, 434, 708, 54, 23, p.soft, 400, 'start');
    rect(340, 512, 682, 2, p.accent);
    text('ردیف: ۱۲     |     صندلی: ۰۵', 330, 538, 708, 57, 25, p.paper, 700, 'start');
    if (title === 'بلیط کنسرت') {
      for (let n = 0; n < 75; n++) {
        const h = 3 + Math.abs(Math.sin(n * 1.7) * Math.cos(n * .23)) * 15;
        rect(340 + n * 9, 615 - h / 2, 2, h, p.soft);
      }
    }
  } else {
    background = '#ffffff';
    rect(0, 0, 794, 17, p.dark);
    rect(0, 17, 794, 5, p.accent);
    if (kind === 'resume') {
      rect(535, 22, 259, 1101, p.dark);
      rosette(664, 111, 45);
      text('نام و نام خانوادگی', 550, 175, 228, 72, 24, p.paper, 700);
      text('عنوان شغلی', 550, 250, 228, 43, 19, p.soft);
      for (const [n, label] of ['اطلاعات تماس', 'مهارت‌ها', 'زبان‌ها'].entries()) {
        text(label, 552, 347 + n * 215, 218, 40, 21, p.soft, 700, 'start');
        rect(564, 395 + n * 215, 190, 2, p.accent);
        text('جزئیات را وارد کنید', 552, 412 + n * 215, 218, 60, 17, p.paper, 400, 'start');
      }
      text(title, 42, 70, 452, 65, 36, p.dark, 700, 'start');
      for (const [n, label] of ['خلاصه حرفه‌ای', 'سوابق کاری', 'تحصیلات', 'دستاوردها'].entries()) {
        text(label, 42, 176 + n * 218, 452, 45, 24, p.mid, 700, 'start');
        rect(43, 223 + n * 218, 445, 2, p.accent);
        text('جزئیات این بخش را وارد کنید.', 42, 238 + n * 218, 452, 80, 20, p.ink, 400, 'start');
      }
    } else {
      rect(48, 57, 698, 110, p.dark);
      rect(48, 167, 698, 4, p.accent);
      text(title, 75, 78, 644, 65, 36, p.paper, 700, 'start');
      const sections = {
        'نامه اداری': ['گیرنده و موضوع', 'متن نامه', 'با احترام'],
        'نامه معرفی': ['گیرنده و موضوع', 'مشخصات فرد معرفی‌شده', 'با احترام'],
        'نامه همکاری': ['گیرنده و موضوع', 'پیشنهاد همکاری', 'با احترام'],
        'برنامه جلسه': ['زمان و مکان', 'دستور جلسه', 'شرکت‌کنندگان', 'تصمیم‌ها'],
        'فرم ثبت‌نام': ['مشخصات شرکت‌کننده', 'اطلاعات تماس', 'جزئیات ثبت‌نام', 'تأیید'],
        'برنامه آموزشی': ['هدف دوره', 'سرفصل‌ها', 'زمان‌بندی', 'ارزیابی'],
        'گزارش فعالیت': ['خلاصه فعالیت', 'دستاوردها', 'چالش‌ها', 'گام‌های بعدی'],
        'گزارش ماهانه': ['خلاصه ماه', 'عملکرد', 'چالش‌ها', 'برنامه ماه بعد'],
        'گزارش پروژه': ['هدف پروژه', 'وضعیت پیشرفت', 'ریسک‌ها', 'گام‌های بعدی'],
        'گزارش پژوهشی': ['پرسش پژوهش', 'روش تحقیق', 'یافته‌ها', 'نتیجه‌گیری'],
        'خلاصه پروژه': ['هدف', 'دامنه', 'دستاوردها', 'گام‌های بعدی'],
      }[title];
      const step = kind === 'letter' ? 265 : 215;
      sections.forEach((label, n) => {
        const y = 219 + n * step;
        rect(708, y, 8, 40, p.accent);
        text(label, 76, y, 615, 45, 24, p.dark, 700, 'start');
        rect(77, y + 49, 638, 2, p.soft);
        text('متن این بخش را وارد کنید.', 76, y + 65, 636, 80, 20, p.ink, 400, 'start');
      });
    }
    rect(48, 1081, 698, 3, p.accent);
  }
  return {
    id: 'template-' + String(catalogIds[index]).padStart(2, '0'), title,
    design: { schemaVersion: 1, page: { width, height, unit: 'px', background: { kind: 'color', color: background } },
      elements, variables: [], guides: [] },
  };
});
fs.writeFileSync(path.resolve(__dirname, '../config/document-templates.json'),
  '[\n' + templates.map(item => '  ' + JSON.stringify(item)).join(',\n') + '\n]\n');
