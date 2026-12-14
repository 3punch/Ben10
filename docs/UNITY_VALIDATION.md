# Unity / Windows Validation — Phase Zero through Phase Three

این سند مرز میان **آنچه در Sandbox اجرا شده** و **آنچه باید روی ویندوز و Unity شما ثابت شود** را مشخص می‌کند. تاریخ تهیه: 2026-12-12.

## ۱. وضعیت فعلی آزمون‌ها

| بررسی | نتیجهٔ Sandbox | محدودیت |
|---|---|---|
| Python Phase Zero + Phase Two + Phase Three + integrity | **۴۰ تست پاس** (شامل ۱۰ تست intake شخصیت و strict JSON) | نیازی به Unity ندارد |
| Deterministic generator + NYC region `--check` | **پاس** — Phase Zero: 97/15/68؛ NYC: 10 ساختمان، 19 سگمنت، 4 tile | NYC sample عمداً ناقص است |
| Unity `.meta` / GUID check | **پاس — 90 GUID یکتا** | Import نهایی با Unity انجام شود |
| C# tree-sitter syntax | **41/41 فایل بدون syntax error** | Type/API/shader compile را ثابت نمی‌کند |
| Preview Vitest | **17/17 تست پاس** — شامل CRC/SHA و هر ۱۶ mesh واقعی | منطق مشترک JS mirror |
| Preview production build | **پاس — Vite 8.4.2**؛ Phase Zero + NYC multi-page با JSON مشترک | بازی انتشار نیست |
| Headless Chromium WebGL | Phase Zero: 8-check mission flow؛ NYC: 16 mesh، 4 tile، focus، LOD، flight، aerial/street **پاس؛ 0 خطای JS** | SwiftShader نرم‌افزاری؛ معیار FPS نیست |
| Blender Hero geometry gate | **Blender 4.5.17 LTS پاس** — `.blend` reopen، edit، GLB reimport، B10P2MSH، خطای bounds 0.0 m | فقط geometry/interchange؛ GPU render نیست |
| Phase Three real FBX/Blender gate | **پاس** — ۳ rig، ۱۲ clip سینتتیک original، 668,576 B source؛ hash stamping، rest/bind hash، curve sampling، loop rejection، byte reproducibility و validator PASS؛ plan SHA `8e0b1a8345fa7a2cf0a7cc3de2e3e2765d495d68c1b0a0e32bd9f8f249ccbf46` | گزارش تازه `/tmp/ben10-phase3-blender-continuation-report.json`؛ Unity Avatar/GPU را ثابت نمی‌کند |
| NYC live HTTP downloader | SODA pagination/cache با mock پاس؛ **HTTP زنده در Sandbox مجاز نیست** | روی اینترنت کاربر اجرا شود |
| Unity 6000.3.30f1 import + compile | **اجرا نشده — Editor در Sandbox نیست** | الزامی روی سیستم کاربر |
| URP 17.3 shader + resource validation | API منبع بررسی شده؛ اجرا نشده | الزامی در Editor و Standalone |
| NUnit EditMode | **32 تست authored؛ اجرا نشده** (17 Phase Zero + 5 Phase Two + 10 Phase Three) | الزامی در Test Runner |
| NUnit PlayMode | **5 تست authored؛ اجرا نشده** — procedural/NaN states، imported Playables/root lock/Tentacle clamp، Beam post-Tick ray/damage، DNAlien post-Tick release/LOS/death cancel، Phase Zero + NYC boot | سه تست همگام‌سازی/procedural نیازی به Setup/Catalog ندارند؛ تست imported بدون Catalog محلی Ignore می‌شود و با pack نباید Ignore باشد |
| Phase Three Unity Humanoid Importer / Animation Lab | Staged importer، AvatarBuilder، URP/BC7/BC5 و Lab نوشته شده؛ **اجرای Unity نشده** | الزامی با pack سینتتیک یا asset تأییدشدهٔ محلی |
| Windows x64 EXE + Zip + size | Automation نوشته شده؛ اجرا نشده | نیازمند Windows Build Support (Mono) |
| RTX 4060 / 16 GB RAM performance | اجرا نشده | نیازمند سخت‌افزار کاربر |

هیچ عدد FPS یا حجم EXE ساختگی گزارش نشده است.

---

## ۲. تست Fresh Clone / Setup

- [ ] یک Clone تازه بدون `Library/`، `Builds/` و `Assets/Generated/` با **6000.3.30f1** باز شد.
- [ ] Package Manager بدون خطای قرمز resolve شد؛ URP `17.3.0`، Test Framework `1.6.0`، uGUI `2.0.0`.
- [ ] Setup خودکار اجرا شد؛ در غیر این صورت `Ben10 → Phase Zero → Create or Repair Project` اجرا شد.
- [ ] در `PhaseZeroUniversalRenderer.asset` فیلدهای Shader resources و `Post Process Data` خالی/None نیستند.
- [ ] `Graphics Settings → Default Render Pipeline` برابر `PhaseZeroURP` است.
- [ ] Quality level فعال نیز `PhaseZeroURP` را دارد.
- [ ] `Player Settings → Color Space = Linear` و `Scripting Backend = Mono` است.
- [ ] `Ben10 → Phase Zero → Open Playable Scene` صحنه را باز کرد.
- [ ] دیدن فقط `PhaseZeroBootstrap` در Hierarchy قبل از Play **طبیعی است**؛ شهر و شخصیت‌ها در Runtime ساخته می‌شوند.
- [ ] با زدن Play هیچ خطای قرمز Console یا صفحهٔ `PHASE ZERO STARTUP ERROR` ظاهر نشد.
- [ ] لاگ `[PhaseZero] Ready | 97 buildings ... | 3 DNAliens | Mono/URP` ثبت شد.

**نتیجه / نسخهٔ دقیق Editor:**

```text
Editor:
OS build:
Unity packages changed? (yes/no + details):
Console errors:
```

---

## ۳. EditMode Tests

از Test Runner تمام تست‌های EditMode را اجرا کنید یا فرمان PowerShell موجود در README را بزنید.

- [ ] **32 / 32 Passed**؛ تعداد Failed/Skipped را هم یادداشت کنید.
- [ ] `Logs/editmode-results.xml` ذخیره شد.
- [ ] سپس PlayMode نیز اجرا شد: پس از Setup در clean fallback **4 Passed + 1 Ignored** (فقط نبود Catalog) و پس از import pack **5 / 5 Passed بدون Ignore**.
- [ ] `Logs/playmode-results.xml` ذخیره شد؛ Beam فقط از Muzzle پس از Tick به target آسیب زد، Spit پیش از Tick ساخته نشد و پس از مرگ لغو ماند، و تست boot هر دو Phase Zero و NYC sample را ساخت و تبدیل به Chromastone را بررسی کرد.
- [ ] پس از اجرای تست‌ها Scene اصلی همچنان بدون خطا Play می‌شود.

در clone تازهٔ batchmode ابتدا `PhaseZeroProjectSetup.CreateOrRepairBatch` را مطابق README اجرا کنید تا Shader Registry ساخته شود. اگر تستی Fail شد، نام تست، Expected/Actual و Stack trace را کامل ارسال کنید.

---

## ۴. Functional Playtest

### شروع و دوربین

- [ ] دکمهٔ شروع، ماوس را Lock و مأموریت را آغاز می‌کند.
- [ ] WASD نسبت به دوربین درست حرکت می‌کند؛ D به سمت راست تصویر می‌رود.
- [ ] دوربین با دیوار برخورد می‌کند و داخل ساختمان نمی‌رود.
- [ ] بن نمی‌تواند از دیوار ساختمان/kiosk عبور کند؛ پرش و قدم‌زدن روی sidewalk درست است.
- [ ] مرز `±244 m` و ارتفاع حداکثر `140 m` اعمال می‌شوند.

### Omnitrix و مبارزه

- [ ] بن با LMB در فاصلهٔ نزدیک به DNAlien آسیب می‌زند؛ هر ضربه 34 و هر دشمن 85 Health دارد.
- [ ] `Q` یا `2` به Chromastone تبدیل می‌کند و 8 واحد شارژ کم می‌شود.
- [ ] تبدیل پی‌درپی توسط cooldown رد می‌شود؛ در فرم بن شارژ بازیابی می‌شود.
- [ ] Beam با LMB به دشمن آسیب می‌زند و با دیوار متوقف می‌شود؛ آسیب از پشت دیوار عبور نمی‌کند.
- [ ] RMB سپر را نشان می‌دهد. ضربهٔ فیزیکی 9 واحد با سپر حدود 4.05 آسیب می‌دهد و شارژ نمی‌سازد.
- [ ] پرتابهٔ سبز 8 واحدی با سپر 1.2 آسیب می‌دهد و 4.42 واحد شارژ برمی‌گرداند.
- [ ] تخلیهٔ کامل شارژ، بازگشت خودکار به بن و cooldown سه‌ثانیه‌ای دارد.
- [ ] هیچ مقدار Charge منفی یا بیشتر از 100 نمی‌شود.

### پرواز

- [ ] `F` فقط در فرم Chromastone و پس از lock کوتاه تبدیل پرواز را عوض می‌کند.
- [ ] `Space` صعود، `C/Ctrl` فرود و `Shift` boost کار می‌کنند.
- [ ] پرواز شارژ بیشتری مصرف می‌کند؛ بازگشت به بن پرواز را متوقف می‌کند.
- [ ] فرود روی زمین و roof ساختمان بدون افتادن داخل collider انجام می‌شود.

### DNAlien و Mission

- [ ] دشمن‌ها قبل از Aggro گشت می‌زنند و در فاصلهٔ مناسب با خط‌دید حمله می‌کنند.
- [ ] لکهٔ سبز Windup قبل از Spit دیده می‌شود؛ پرتابه با دیوار برخورد می‌کند.
- [ ] دشمن‌ها روی هم انباشته نمی‌شوند و در برخورد با ساختمان مسیر منطقی دارند.
- [ ] Beacon قبل از مرگ **هر سه** DNAlien باز نمی‌شود.
- [ ] پس از مرگ سومین دشمن Shield beacon خاموش و رنگ آن سبز می‌شود.
- [ ] `E` در فرم بن، خارج شعاع 6 متر یا بدون نگه‌داشتن کلید مأموریت را کامل نمی‌کند.
- [ ] رها کردن `E` باعث decay پیشرفت می‌شود؛ نگه‌داشتن 1.6 ثانیه با Chromastone مأموریت را Complete می‌کند.
- [ ] Best time ذخیره می‌شود؛ Fail/Retry و Pause/Resume درست کار می‌کنند.
- [ ] حداقل 5 بار Restart متوالی بدون duplicate city، از دست رفتن کنترل یا رشد واضح حافظه انجام شد.

### ظاهر و صدا

- [ ] هیچ جسم صورتی کامل (Missing Shader) وجود ندارد.
- [ ] پرتو، سپر، hit burst، ring تبدیل و beacon دیده می‌شوند.
- [ ] صداهای سنتزشده پخش می‌شوند و Volume slider در Pause اعمال/ذخیره می‌شود.
- [ ] HUD در 1600×900 و 1920×1080 بریده نمی‌شود و نشانگر Beacon لبهٔ صفحه درست است.

---

## ۴-ب. Functional Validation فاز ۲ NYC

راهنمای کامل کامپایل و Blender در [`PHASE_TWO_NYC_PIPELINE.md`](PHASE_TWO_NYC_PIPELINE.md) است.

- [ ] `Ben10 → Phase Two (Experimental) → Open NYC Sample Scene` بدون Exception صحنه را ساخت و `Validate NYC Sample Payloads` هر ۱۶ فایل را Verify کرد.
- [ ] در همان صحنه با زدن Play شخصیت روی خیابان CSCL Spawn شد؛ شخصیت داخل collider گیر نکرد و پایین جاده نیفتاد.
- [ ] WASD/پرش/تبدیل/Beam/Shield و HUD مشترک با فاز صفر کار کردند و جاده‌ها سایهٔ acne/self-shadow نداشتند.
- [ ] هر ۳ DNAlien شکست خوردند، Beacon باز شد و مأموریت کامل شد.
- [ ] پرواز از مرکز به لبهٔ نمونه LOD0 را به LOD1 تغییر داد و بازگشت LOD0 را بازیابی کرد؛ در Console خطای CRC/SHA یا async load دیده نشد.
- [ ] F3 آمار tile/collider را نشان می‌دهد؛ `Collider Count` شامل collider مستقل surface است.
- [ ] `Create or Repair Project` فاز صفر پس از ساخت صحنهٔ Phase Two، آن را از Build Settings حذف نکرد؛ فاز صفر همچنان اولین صحنه است.
- [ ] در `PhaseTwoHeroTileImporter → Import Hero Tile` یک خروجی `.hero.b10mesh` تست شد و فقط LOD0 جایگزین شد؛ collision و LOD1 ثابت ماندند.
- [ ] اگر preset 900 متر یا Manhattan دانلود شد، نتیجهٔ `sync_region.py`، زمان اولین load، peak RAM/VRAM و FPS گزارش شود.

---

## ۴-ج. Functional Validation فاز ۳ — Characters & Animation

راهنمای کامل pack و فرمان‌ها در [`PHASE_THREE_CHARACTERS.md`](PHASE_THREE_CHARACTERS.md) است. برای تست بدون دانلود، دستورهای «RawAssets/SyntheticQA» همان سند را اجرا و plan آن را import کنید (fixture فقط برای QA است و پیش از انتشار Remove شود)؛ یا pack محلی Approved خود را import کنید. هیچ asset third-party تأییدنشده‌ای وارد پروژه نکنید.

- [ ] `Import Approved Character Pack...` و سپس `Validate Current Character Catalog` هر دو PASS شدند؛ Console خطای Avatar/T-pose/muscle clip/SHA ندارد.
- [ ] `Open Character Animation Lab` برای هر سه ID در حالت Catalog و Force Procedural اجرا شد؛ speed slider از idle به walk/run می‌رود و root از CharacterController جدا نمی‌شود.
- [ ] Jump/Fall/Flight/Death و Melee/Beam/Shield/Spit/Hit بدون T-pose، snap نامناسب یا hitch واضح loop اجرا می‌شوند.
- [ ] قد/پاها متری است و markerهای Muzzle/Chest/Omnitrix روی محل درست می‌مانند؛ scale تبدیل `0.08→1` اندازه badge/socket را خراب نمی‌کند.
- [ ] Projectile/charge و Meleeِ DNAlien با release در windup `0.45s` هماهنگ‌اند؛ Beam از دست Chromastone شروع می‌شود و damage فوری Ben با impact pose هر دو backend هم‌زمان است.
- [ ] `Use Procedural for ... Only` فقط همان شخصیت را برمی‌گرداند و دو entry دیگر سالم می‌مانند؛ پس از غیرفعال کردن هر سه یا Remove Pack نیز Build خودکار procedural را حفظ می‌کند؛ import دستیِ حاوی همان ID آن را restore می‌کند.
- [ ] هر دو صحنهٔ Phase Zero و NYC با ترکیب imported/procedural و نیز fallback کامل، mission/HUD/transformation/combat را حفظ می‌کنند.
- [ ] تمام materialها URP و بدون صورتی/missing texture هستند؛ normal و maskها linear تنظیم شده‌اند.
- [ ] پس از Build، `CHARACTER_ATTRIBUTION.txt` کنار EXE وجود دارد و با notices pack سازگار است.

---

## ۵. Windows Standalone Build

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\build_windows.ps1 -Zip
```

- [ ] Build بدون خطا با `StandaloneWindows64 + Mono2x + LZ4HC` تمام شد.
- [ ] EXE و `Ben10-PhaseZero_Data` کنار هم وجود دارند.
- [ ] Zip هر دو را دارد؛ استخراج Zip در یک پوشهٔ تازه و اجرای EXE بدون Editor موفق است.
- [ ] `phase-zero-build-report.json` مقدار `underFiveGiB: true` دارد.
- [ ] خروجی `Installed payload` اسکریپت نیز زیر 5 GiB است و خطای بودجه نداده است.
- [ ] تست Functional اصلی در EXE هم انجام شد؛ شیدرها فقط در Editor درست نیستند.
- [ ] Alt+Tab بازی را Pause می‌کند و بازگشت به آن ادامه می‌دهد.
- [ ] `Player.log` هیچ Exception تکرارشونده‌ای ندارد.
- [ ] اگر Catalog فعال بوده، `CHARACTER_ATTRIBUTION.txt` داخل build و Zip موجود است؛ در fallback کامل نیازی به آن نیست.
- [ ] اگر NYC scene در Build Settings فعال بوده، در Build Settings داخل player نیز حضور دارد و Phase Zero scene شماره صفر است.

**گزارش Build:**

```text
Unity reported MiB:
Installed payload MiB:
Zip extracted & launched:
Player.log errors:
```

---

## ۶. Performance Pass روی سخت‌افزار هدف

### شرایط یکسان

- بازی Standalone، نه Editor Play Mode.
- سایر برنامه‌های سنگین بسته؛ لپ‌تاپ به برق وصل و در Performance mode.
- Resolution و Render Scale یادداشت شود.
- هر سناریو 60 ثانیه پس از 15 ثانیه warm-up اندازه‌گیری شود.

| سناریو | Resolution / Scale | Avg FPS | 1% low | Frame ms | VRAM | RAM | یادداشت |
|---|---|---:|---:|---:|---:|---:|---|
| Ground combat: 3 AI + Beam + Shield | | | | | | | |
| Boost flight through avenue | | | | | | | |
| 140 m / view toward central skyline | | | | | | | |
| 10-minute soak + 5 restarts | | | | | | | |

هدف اولیه: نزدیک به **60 FPS در 1080p** و VRAM ترجیحاً زیر **6.5 GB** برای حفظ حاشیهٔ امن روی کارت 8 GB. اگر هدف محقق نشد، فقط یک متغیر در هر Pass عوض شود:

1. Render Scale `1.0 → 0.85`
2. Shadow Distance `85 → 65`
3. MSAA `2x → Off`

نتیجهٔ قبل/بعد را همراه عکس `F3` ثبت کنید. تصمیم LOD، کیفیت texture و شخصیت‌های سنگین‌تر بعد از همین داده گرفته می‌شود.

---

## ۷. Troubleshooting

### `Required shader not found` یا اجسام صورتی

`Ben10 → Phase Zero → Create or Repair Project` را اجرا کنید. مطمئن شوید URP فعال و Registry ساخته شده است. لاگ کامل را بفرستید؛ پکیج‌ها را به نسخهٔ قدیمی Template دانلود نکنید.

### `PostProcessData` یا Renderer shaders برابر None است

Setup از `ResourceReloader.ReloadAllNullIn` و مسیر رسمی `Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset` استفاده می‌کند. اگر None دیدید، یک خطای resolve/import پکیج وجود دارد؛ Console و Package Manager را ارسال کنید.

### دکمه‌ها کار می‌کنند ولی حرکت/دوربین کار نمی‌کند

روی Start کلیک کنید تا Cursor Lock شود. پروژه از Legacy Input Manager استفاده می‌کند؛ در `Player Settings → Active Input Handling` مقدار `Input Manager (Old)` یا `Both` لازم است. پکیج Input System برای فاز صفر نصب نشده است.

### `-executeMethod` پیدا نشد یا Build Target پشتیبانی نمی‌شود

ابتدا اجازه دهید compile Editor بدون خطا تمام شود و ماژول **Windows Build Support (Mono)** برای همان Editor نصب باشد. نام method دقیق است:

```text
Ben10.PhaseZero.Editor.PhaseZeroBuild.BuildWindowsFromCommandLine
```

### دیسک پر شد

Unity را ببندید. Cacheها و Buildهای قدیمی را جابه‌جا/پاک کنید، نه `Assets/` یا `Packages/` را. `Library/` بازتولیدپذیر است ولی حذفش import بعدی را طولانی می‌کند. برای کار سنگین شهر واقعی از درایو دوم یا فضای آزاد بیشتر استفاده کنید.

---

## ۸. قالب پیام بازخورد

```text
مرحله: Fresh import / EditMode / Play Mode / Standalone / Performance
Unity: 6000.3.30f1
Windows + CPU + GPU (لپ‌تاپ/دسکتاپ):
نتیجهٔ مورد انتظار:
نتیجهٔ واقعی:
گام‌های تکرار خطا:
فایل‌های پیوست: Editor.log یا Player.log / test XML / build report / عکس F3
```
