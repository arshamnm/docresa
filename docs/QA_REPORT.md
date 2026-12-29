# Docresa QA report

29 December 2026 · [User manual](USER_MANUAL.md) · Local development build · [Test record](tracking/sessions/S0039.md)

## 1. Issues

**Fix the dataset editor before relying on it for unsupervised production.** I completed the manual’s certificate example, but twice lost an edit by moving straight to generation. In a wide table, the first column’s contents appeared under headers from the opposite end. Both problems can result in polished files containing incorrect information.

P0 means a risk to data integrity, P1 means a significant obstacle to completing or trusting the task, and P2 means avoidable friction. These are proposed priorities. Usability judgments are expert observations, without participant testing.

### P0 · 01 · Leaving the table silently discards the latest edit

**Reproduced twice.** In a saved two-row table, change علی to علی QA and immediately click «تنظیم تولید» in the workspace navigation. Wait over two seconds and reopen the table. Both times the value was علی. No confirmation appeared. Reloading 1.6 seconds after adding the second row also returned just one row. Waiting for the saved indicator preserved both rows.

The [dataset editor](../apps/web/src/app/dataset-client.tsx#L141) schedules saving after 1.8 seconds and cancels the timer on unmount. The natural next step can therefore send a previous version to production. A beginner may take «ذخیرهٔ خودکار فعال است» as permission to leave. A fast operator is particularly likely to hit the timing window.

**Pass condition** — Edit and immediately navigate, use Back, reload or sign out. The new value must survive or the user must get a clear chance to stay. A failed save must preserve the draft. Verify the new value in a generated file.

### P0 · 02 · Wide tables put values under unrelated headers

**Reproduced at 1024 × 768.** Import a CSV with 500 rows and 100 columns named c0 through c99. Save it, open the grid and edit the first cell. The visible headers included c99 and c98 while the focused input belonged to c0. At the initial scroll position, c0’s header started at x=26,082 and its first value at x=501. The last value started at x=−21,081. Scrolling fully right brought the first header into view and moved the first value to x=−25,084. Moving down 32 rows kept the mismatch.

This is a display and editing defect. I did not establish corruption of the stored column order. Someone correcting a name or identifier has no reliable visual indication of which field they are changing.

![The edited first value and the far-end column headings in the saved grid](qa/S0039/wide.png)

**Pass condition** — Header and cell boundaries stay aligned through both scroll extremes, resizing, zoom and keyboard movement. All 100 columns remain reachable. Repeat with three distinctly named columns on a phone. Compare the [grid layout](../apps/web/src/app/ui.css#L209) and [virtual rows](../apps/web/src/app/dataset-client.tsx#L212).

### P1 · 03 · A first-time user runs out of steps after designing a document

Create a document, add a recipient variable and open «تنظیم تولید» before creating any data. The document is selected, but the dataset menu contains only «انتخاب مجموعه‌داده». There is no explanation or local create/import action. I left via the sidebar, made a table and returned via the generation link. Both selectors were blank. Users must remember the original document and how the two objects relate.

The same problem starts one step earlier. An empty table invites users to paste, yet there is no data cell until they add a row. The [multi-cell paste handler](../apps/web/src/app/dataset-client.tsx#L224) is attached to data cells. The only input initially available is the column heading. Enter on the final row stayed there during testing.

**Pass condition** — From an empty account, a person can paste two names, return to the same document and see both names in preview without searching the sidebar or reading the manual.

### P1 · 04 · History gives conflicting answers about whether files are ready

On the PDF and JPEG submissions, the queued batch said the file had expired in Persian year **−۶۲۱**. After automatic refresh, the summary reported two successes and offered ZIP download while both expanded rows still said «در انتظار». Manually refreshing the PDF rows changed them to «موفق». The archive was valid. This is a reporting error, not evidence that generation failed.

The [history screen](../apps/web/src/app/batches-client.tsx#L25) polls summaries every four seconds, while row details load separately. It displays a supplied expiry even while queued. The final date lacks remaining time and uses the browser time zone without explicitly selecting Tehran.

![Completed JPEG job with two pending rows and an active ZIP button](qa/S0039/history.png)

**Pass condition** — No expiry before a real artifact exists. Expanded rows converge automatically when a batch finishes. Show a Tehran deadline and remaining time. Test queued, running, partial, expired and completed states.

### P1 · 05 · Different runs are difficult to distinguish

After PDF, PNG and JPEG runs, three collapsed cards had the same heading «تکمیل شد», counts and controls. No document name, dataset, format or start time was visible. I had to inspect the rows or download to distinguish them. The ZIP name is a batch identifier. This creates a wrong-file risk when several versions have the same recipient count.

**Source finding** — The [list request](../apps/web/src/app/batches-client.tsx#L25) asks for 50 entries with no visible next-page control. I did not create 51 jobs. Confirm older-run retrieval before promising full history.

**Pass condition** — Choose the right run from three same-count jobs without opening a ZIP. Find an older retained job beyond the first 50.

### P1 · 06 · Unit changes invalidate A4 and Persian digits disappear

On «سند خالی جدید», choose A4 portrait and switch millimetres to centimetres. The form changes to custom and keeps 210 × 297. Submission fails with a 10–2000 mm warning. Separately, selecting the width and inserting ۲۱۰ in Chromium left it blank. The [form](../apps/web/src/app/workspace-client.tsx#L141) uses numeric inputs and changes the unit without converting the displayed values. The [brief](plans/Docresa_Phase_1_Frontend_Brief.md) calls for Persian and Latin digits.

**Pass condition** — A4 becomes 21 × 29.7 cm and round-trips without changing the page. Test ۲۱۰, 210, decimal separators and min/max boundaries. Give corrections in the selected unit beside the field.

### P1 · 07 · Failed SVG import hides the remedy and then the reason

Upload a small SVG containing a live text element. The file was rejected as documented. A temporary message exposed `svg_text_requires_outline`. After it disappeared, the view showed a long ID and «ناموفق», with no file picker or local retry. The manual explains conversion to paths, but the screen where the user needs that instruction does not. No supported formats were visible in the initial page text.

**Pass condition** — After the message timeout, the reason, corrective action and file replacement control remain available. Keep the title. Put the diagnostic ID under details.

### P1 · 08 · Validation makes a correct setup look unfinished

An exact match for «نام گیرنده» was selected automatically. «اعتبارسنجی تنظیمات» remained disabled until I checked «تأیید اتصال». The screen did not identify the missing action next to the disabled button. Validation then showed two valid rows, repeated the same clipping warning twice, added two more explanations about preview coverage and required acknowledgment. Both short names fit. A configured clipping policy and an observed overflow need distinct wording.

**Pass condition** — State the remaining action beside validation. Acknowledge each distinct risk once. Separate confirmed errors, potential clipping and rows that have not been visually checked. Provide a jump to the affected field or row.

### P2 · 09 · The desktop requirement appears after creation

At 390 × 844 with touch emulation, I could name and create a document. Only then did the editor explain that a larger display was required. The header still offered save, preview, generation and return, with a second return link below. The [desktop restriction](../apps/web/src/app/editor/editor.module.css#L350) is allowed by the brief. The late warning is the usability issue. [Phone screenshot](qa/S0039/phone.png)

**Pass condition** — Before creation, explain what can be done on this device. Offer a clearly named save-for-desktop path and direct access to data and downloads.

### P2 · 10 · The default editor can make a valid template look broken

At 1024 × 768, the manual’s `recipient_name` placeholder wrapped beneath «گواهی حضور» and was visibly cut off in the default text box. Both real names fit the PDFs. The layer still read «متن تازه». The variable dialog initially suggested `field_1` and «متغیر 1», requiring a novice to understand a stable key before seeing personalization. The two-row icon toolbar and separate preview modes make it harder to identify the next action. [Editor screenshot](qa/S0039/d.png)

**Pass condition** — A new user can insert a recipient name, see a realistic example and distinguish a clipped placeholder from a clipped output. Preserve access to the stable key for experienced users.

### P2 · 11 · Fixed import errors still look active

Import a CSV with headers `name,name` and row `Sara,00125`. Change the second header to `code` and Tab away. Save became enabled and the general invalid-input message cleared, but «نام ستون تکراری است» remained. A user cannot tell whether saving is safe. The leading zeros remained visible.

**Pass condition** — Recompute or mark the original warning resolved immediately. Restore the warning if the duplicate returns. Associate it with both affected headers.

### P2 · 12 · Typing costs rise sharply in a large saved table

At 1024 × 768, ten keystrokes in a two-row, one-column table took a median **9 ms** from keydown to the second animation-frame callback. In the 500 × 100 table the median was **70.5 ms**, with four samples at 132–136 ms. This is a local responsiveness proxy, not INP. The large grid mounted 1,900 cell inputs at one sampled position. The [editor](../apps/web/src/app/dataset-client.tsx#L219) virtualizes rows but renders every column in those rows.

**Pass condition** — Repeat the same fixture and key sequence in a production build. Profile input, repaint, horizontal scrolling and undo. Confirm edits remain visible and correct while typing quickly.

## 2. Improvements

### First priority — make the path from design to download safe

1. **Save before leaving.** Use a shared pending-save state for navigation and generation. Show «در حال ذخیره…», then the saved time. If saving fails, offer «تلاش دوباره» and «ماندن در جدول». Only discard on an explicit choice. Use the same guard for document and table transitions.
2. **Give the grid one coordinate system.** Calculate one column layout for the sticky heading and virtual rows. Keep their widths, horizontal origin and scroll container identical. Highlight the active header and row. Test with distinct values such as a name, an ID with leading zeros and a date so a swapped column is obvious.
3. **Make the last step unambiguous.** Show document, dataset, format, submission time, progress and one primary action on each history card. For example, «گواهی حضور · گیرندگان · PDF · ۲ فایل». Use a recognizable ZIP name with a short unique suffix. Preserve the technical ID in details.

### Give beginners a short first success

Keep the current library and add one optional **«ساخت اولین گواهی»** action to the empty workspace. Use the manual’s real example. Let people skip the guide at any point.

1. **«طرح را انتخاب کنید»** — Start with a ready A4 example, a blank page or an imported design. Show a small finished certificate so users know what they are making.
2. **«نام‌ها را وارد کنید»** — Show an editable first row and a large paste target. Offer «از اکسل بچسبانید», «انتخاب فایل» and «استفاده از جدول قبلی». Make the example values clearly replaceable. Keep the document selected through every branch.
3. **«جای نام را مشخص کنید»** — Let the user select a text position and choose «نام گیرنده». Generate the internal key automatically, show the first real value and put key editing under advanced settings. Explain the relationship with «برای هر ردیف، یک گواهی با نام همان ردیف ساخته می‌شود.»
4. **«نتیجه را بررسی کنید»** — Show the first and longest names plus the number of files. If a match needs approval, say «برای ادامه، اتصال نام گیرنده را تأیید کنید.» Keep detailed mapping available. For an actual overflow, link to that row and the text box.
5. **«ساخت ۲ فایل PDF»** — State the consequence on the button. Keep the progress card visible until «دریافت ۲ گواهی در یک فایل ZIP» is ready. Explain that the ZIP contains separate files.

### Keep repeat work fast

- Retain direct access to the full editor, shortcuts, existing datasets and reruns. Offer a compact review of saved mappings, changed headers and missing fields. Preserve explicit approval when a mapping changes.
- Distinguish «اجرای دوباره با داده‌های قبلی» from «استفاده از آخرین داده‌ها». Show revision dates before submission so a corrected spreadsheet is never silently bypassed.
- Support search by document, dataset and output format in history. Make long jobs easy to revisit. Refresh active work and visible row details together, then slow or stop polling when idle. The current four-second timer schedules about 15 list requests per minute per open tab even with all jobs complete.
- For wide grids, profile rendering only visible columns and isolating the active cell’s updates. Preserve keyboard focus, RTL order, paste, leading zeros and undo across virtual boundaries.

### Improve clarity and accessibility throughout

- Keep the approved visual direction. Pair uncommon icons with short labels on first use, especially add variable, insert into text and add row. Show labels on keyboard focus as well as hover. Use a layer’s first text words as its initial name.
- Use persistent inline feedback for errors that require action. For SVG, show «متن‌های فایل SVG را در نرم‌افزار طراحی به مسیر تبدیل کنید، سپس فایل را دوباره انتخاب کنید.» Offer «انتخاب فایل دیگر». Reserve short notifications for completed actions.
- Keep dates and counts consistent in Farsi interface text while preserving user-entered digits and identifiers. Give the variable dialog an accessible name using its existing heading. Chromium’s accessibility snapshot reported an unnamed dialog with the heading inside.
- Separate «نمایش نمونه در ویرایشگر» from «پیش‌نمایش با دادهٔ واقعی». Indicate which row and saved version are shown. Default to a readable example when a long technical key would be clipped.

### How to verify ease of use

Run moderated sessions with five people unfamiliar with templates and five frequent spreadsheet or design users. These are proposed acceptance targets, not measured outcomes.

- **First use** — Without the manual, make two named certificates and locate the ZIP. Target at least four of five beginners finishing unaided in ten minutes. Ask them to explain what will change between files before submission.
- **Recovery** — Give each person a duplicate heading, an unsupported SVG and one long name. Measure time to the first useful corrective action, wrong turns and whether anyone dismisses a real overflow.
- **Repeat use** — Change one recipient, immediately open generation, create a new run and find the correct ZIP among three similar runs. Target all five experienced users finishing within three minutes with no stale values or wrong downloads.
- **Safety** — Require zero silent losses, wrong-column edits or incorrect recipients across both groups. Inspect the actual output. Record assistance, time, first-click choice and confidence separately.

## 3. Test evidence and limits

### Functional results

- A mismatched signup password produced a Farsi correction. Correcting it opened the workspace. The editor accepted Farsi text and a required variable. Preview focused its close button and Escape closed it.
- Created an A4 certificate, entered سارا and علی directly, saved, associated «نام گیرنده», validated both rows and reviewed both previews. The downloaded ZIP held two PDFs and a manifest. Rendered PDF excerpts show [سارا](qa/S0039/pdf1.png) and [علی](qa/S0039/pdf2.png).
- Reran with PNG and JPEG. Each final archive held two 1240 × 1754 images and a manifest. Both archives passed integrity checks. Decoded image differences were confined to the name region. While PNG was queued, the first available download belonged to the earlier PDF run. The completed PNG card subsequently returned PNG files.
- The full-size CSV preview showed 20 rows per page across 25 pages. The saved grid retained leading zeros. Arrow Down moved from row 1 to row 33. Undo reversed the last typed character. The failed SVG test exercised rejection only.

### Performance measurements

Chromium 161.0.8219.4, Windows, localhost:3000, development server, warm browser cache, no simulated throttling. Three full navigations per route at 1440 × 844. Median milliseconds from browser navigation timing, rounded. First paint of content can precede usable data.

| View | First response byte | First contentful paint | Load event end |
| --- | ---: | ---: | ---: |
| Landing | 23 | 44 | 66 |
| Signup | 21 | 48 | 72 |
| Documents | 22 | 44 | 56 |
| New document | 27 | 56 | 66 |
| Editor | 30 | 56 | 63 |
| Saved table | 28 | 56 | 68 |
| Generation | 21 | 48 | 72 |
| History | 18 | 44 | 48 |
| Account | 22 | 48 | 58 |

The 500 × 100 CSV took 548 and 547 ms from fixture preparation through visible preview inputs, including two scripted 150 ms waits per run. One save-to-first-cell observation took 478 ms. The keydown test used ten digits 130 ms apart, one series per table. An initial landing navigation exceeded a 2.3-second test timeout. Its cause was not isolated. Warm medians cannot rule out slow first use. No production throughput, concurrency or percentile claims follow from these samples.

### Coverage boundaries

Checked page-level horizontal overflow at 320, 390, 768, 1024 and 1440 CSS pixels on the nine views above plus dataset import. None exceeded the viewport in the sampled states. This check missed the internal grid failure, which required visual inspection. Light and dark editor views were sampled. The 390 px creation test used mobile touch emulation. Remaining widths used resized desktop Chromium.

No physical phone, native Persian IME, screen reader, Firefox, Safari, full contrast or motion audit, participant study, production load test, SMTP recovery, account deletion, offline conflict, job cancellation, expiry waiting, successful layered design import or XLSX round trip was completed in this review. This is a focused QA report, not milestone acceptance.
