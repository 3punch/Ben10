# Ben 10 — Times Square Signal (Phase Zero + NYC + Character Pipeline)

پروتوتایپ **رایگان و غیرتجاری** هواداران Ben 10 با حس‌وهوای **Ultimate Alien**؛ ساخته‌شده برای **Unity 6000.3.30f1 LTS + URP 17.3**، بدون دانلود Asset پولی یا وابستگی اجباری به مدل آماده.

> **وضعیت صادقانه:** فاز صفر به‌عنوان صحنهٔ پیش‌فرض حفظ شده است. فاز ۲ اکنون یک پایپ‌لاین آزمایشی با fixture واقعی NYC (`5zhs-2jue` + `inkn-q76z`)، کامپایلر باینری/LOD/streaming، صحنهٔ آزمایشی Unity، مسیر Blender→glTF و NYC Explorer وب دارد. نمونهٔ ثبت‌شده **۱۰ ساختمان و ۱۹ سگمنت خیابان واقعی** است و عمداً ناقص است؛ تمام Times Square یا Manhattan هنوز کامپایل نشده. تست‌های Python/JS، build وب، Chromium و round-trip هندسی Blender 4.5 انجام شده‌اند. **فاز ۳ (شخصیت و انیمیشن)** نیز intake امن FBX/licence، Humanoid Playables، fallback مستقل و importer تراکنشی را اضافه کرده است؛ gate واقعی Blender با سه rig و ۱۲ clip سینتتیک original پاس شده، اما هنوز هیچ asset third-party تأیید یا وارد بازی نشده است. محیط توسعهٔ فعلی Unity ندارد؛ بنابراین **compile/import نهایی Unity، ۳۲ تست EditMode و ۵ تست PlayMode نوشته‌شده، Humanoid/URP روی GPU ویندوز، EXE نهایی و FPS روی RTX 4060 هنوز باید روی سیستم شما تأیید شوند.** چک‌لیست در [`docs/UNITY_VALIDATION.md`](docs/UNITY_VALIDATION.md)، راهنمای شخصیت در [`docs/PHASE_THREE_CHARACTERS.md`](docs/PHASE_THREE_CHARACTERS.md) و راهنمای داده در [`docs/PHASE_TWO_NYC_PIPELINE.md`](docs/PHASE_TWO_NYC_PIPELINE.md) است.

## فاز صفر چه چیزی دارد؟

- بلوک‌بندی تعیین‌شدهٔ **۵۰۰×۵۰۰ متر** با الهام از میدان تایمز: ۹۷ ساختمان قابل‌بازی، ۱۵ تابلوی نئون، Broadway مورب، پلازا، پله‌های قرمز، kiosk، نیمکت و ۶۸ ساختمان دور دست.
- شخصیت سوم‌مرتبه با دوربین برخورددار، حرکت/شتاب/پرش، پرواز Chromastone و محدودیت مرز و ارتفاع.
- بن، Chromastone و DNAlien با rigهای **رویه‌ایِ همیشه‌در‌دسترس** و قرارداد مشترک `ICharacterVisual`؛ امکان جایگزینی مستقل هرکدام با FBX تأییدشده بدون حذف fallback؛ تبدیل با هزینه، cooldown، تخلیهٔ شارژ و بازگشت خودکار به بن.
- مشت بن، پرتو انرژی Chromastone، سپر جذب انرژی و صداهای موقت سنتزشده.
- **سه نمونه از یک archetype دشمن DNAlien** با گشت‌زنی، Aggro، جدایی از هم، پرهیز از مانع، خط‌دید، حملهٔ نزدیک و پرتابهٔ تلگراف‌شده.
- یک مأموریت کوتاه کامل: شکست هر سه DNAlien → باز شدن سپر Beacon → تبدیل به Chromastone و نگه‌داشتن `E` در نزدیکی Beacon → زمان‌سنجی و بهترین رکورد.
- HUD کامل: Health/Charge، Objective، Crosshair/Hit marker، نوار جان دشمن، نشانگر داخل/خارج صفحهٔ Beacon، Pause/Win/Fail، Volume و آمار `F3`.
- Setup خودکار URP، Shader Registry و Scene؛ build خودکار **Windows x64 / Mono2x / LZ4HC** و گزارش اندازه با سقف **۵ GiB**.
- پیش‌نمایش جداگانهٔ Three.js/WebGL که **دقیقاً همان دو فایل JSON شهر و تعادل Unity** را می‌خواند.

این فاز هنوز شهر واقعی Manhattan با نقشه‌برداری دقیق، مدل نهایی شخصیت، انیمیشن استودیویی یا بازی کامل نیست. دادهٔ شهر یک blockout اصلی و deterministic است، نه ساختمان‌های Surveyed نیویورک. دادهٔ واقعی فقط در صحنه/Explorer جداگانهٔ **فاز ۲ آزمایشی** وارد می‌شود و جای این blockout را نمی‌گیرد.

---

## شروع سریع در ویندوز

### ۱. پیش‌نیازها

1. **Unity Hub** و Editor دقیق **`6000.3.30f1`**.
2. در ماژول‌های نصب Unity فقط **Windows Build Support (Mono)** لازم است. برای فاز صفر به Android، iOS، WebGL module، Visual Studio سنگین یا HDRP نیاز نیست.
3. Git برای دریافت پروژه.
4. اختیاری برای ابزارهای بیرون Unity:
   - Python 3.10+ برای تست/بازتولید شهر و metadata؛ برای کامپایل دادهٔ NYC بسته‌های `tools/requirements-phase2.txt`.
   - Node.js 22.12+ و npm برای پیش‌نمایش وب.
   - Blender 4.2+ فقط برای ادیت اختیاری Hero Tile (با `4.5.17 LTS` تست شده).

اگر Unity روی درایو دیگری نصب است مشکلی نیست؛ مسیر `Unity.exe` را به اسکریپت Build بدهید.

### ۲. باز کردن پروژه

```text
Unity Hub → Open / Add project from disk → پوشهٔ Ben10
```

1. پروژه را با **6000.3.30f1** باز کنید و اجازه دهید Package Manager و import اول تمام شود.
2. Setup پس از اولین import به‌صورت خودکار اجرا می‌شود و این موارد را می‌سازد:
   - `Assets/Generated/PhaseZero/PhaseZeroURP.asset`
   - `Assets/Generated/PhaseZero/PhaseZeroUniversalRenderer.asset`
   - `Assets/Resources/PhaseZero/PhaseZeroShaderRegistry.asset`
   - `Assets/Scenes/PhaseZero.unity`
3. اگر Scene باز نشد، از منوی Editor اجرا کنید:

```text
Ben10 → Phase Zero → Create or Repair Project
Ben10 → Phase Zero → Open Playable Scene
```

4. `Play` را بزنید و در صفحهٔ شروع روی دکمهٔ مأموریت کلیک کنید.

فایل‌های Generated و Scene به‌عمد در Git نیستند تا Setup بتواند آن‌ها را متناسب با همان نسخهٔ URP بازتولید کند. باقی `ProjectSettings` هم در اولین باز کردن توسط Unity ساخته می‌شوند.

### ۳. Packageهای مورد انتظار

| Package | Pin | دلیل |
|---|---:|---|
| Universal RP | `17.3.0` | نسخهٔ متناسب با Unity 6000.3 |
| Test Framework | `1.6.0` | نسخهٔ built-in مورد انتظار Unity 6000.3 |
| Unity UI / uGUI | `2.0.0` | HUD فاز صفر |

اگر Unity پیشنهاد ارتقای خودکار Package می‌دهد، قبل از ثبت نتیجهٔ پایدار ارتقا ندهید. اگر Package خطا دارد، از `Window → Package Manager` و Console عکس/لاگ بگیرید.

---

## فاز ۳ — شخصیت و انیمیشن

بازی بدون هیچ دانلود اضافه‌ای با rigهای procedural کار می‌کند. برای ارتقای یک یا هر سه شخصیت با asset اصلی/مجاز:

- validator ورودی، licence/provenance، SHA-256، topology، UV/texture، ۱۷ استخوان Humanoid، T-pose، وزن skin، scale و budget را fail-closed بررسی می‌کند؛
- Blender audit علاوه بر rig، rest/bind transforms، loop seam، in-place root motion و static clipهای نامعتبر را بررسی می‌کند؛
- Unity importer فایل‌ها را دوباره hash می‌کند، Avatar و muscle clip می‌سازد، material را به URP و texture را به BC7/BC5 تبدیل می‌کند و prefab را پیش از تعویض pack قبلی verify می‌کند؛
- locomotion متری، Jump/Fall/Flight/Death و upper-body AvatarMask برای Melee/Beam/Shield/Spit/Hit از Playables استفاده می‌کند؛ `CharacterController` مرجع حرکت باقی می‌ماند؛
- منوی rollback جدا برای Ben، Chromastone و DNAlien و **Character Animation Lab** برای مقایسه با procedural وجود دارد.

شروع با کپی `tools/phase3/character_pack.example.json` در `RawAssets/Characters/` و سپس:

```text
Ben10 → Characters (Phase Three) → Import Approved Character Pack...
Ben10 → Characters (Phase Three) → Open Character Animation Lab
```

دستورهای Blender/Unity CLI، بودجه‌ها و قواعد عدم استفاده از چهرهٔ بازیگر یا فایل ripped در [`docs/PHASE_THREE_CHARACTERS.md`](docs/PHASE_THREE_CHARACTERS.md) هستند.

---

## کنترل‌ها

| کلید | بن | Chromastone |
|---|---|---|
| `W A S D` / Arrow keys | حرکت | حرکت |
| Mouse | چرخش دوربین | چرخش دوربین / نشانه‌گیری |
| `Shift` | شتاب | شتاب پرواز هنگام پرواز |
| `Space` | پرش | صعود هنگام پرواز |
| `Left Ctrl` یا `C` | — | فرود هنگام پرواز |
| LMB | مشت | پرتو پیوستهٔ انرژی |
| RMB | — | سپر؛ آسیب انرژی را به ۱۵٪ کاهش می‌دهد و بخشی را به شارژ تبدیل می‌کند |
| `Q` یا `Tab` | تبدیل به Chromastone | بازگشت به بن |
| `1` / `2` | انتخاب بن / Chromastone | انتخاب بن / Chromastone |
| `F` | — | روشن/خاموش کردن پرواز |
| `E` نگه‌دارید | — | جذب Beacon پس از شکست هر سه دشمن |
| `Esc` | توقف / ادامه | توقف / ادامه |
| `F1` / `F3` / `F11` | راهنما / آمار / تمام‌صفحه | همان |
| `R` | تلاش دوباره پس از پایان یا در Pause | همان |

**تاکتیک:** وقتی دهان DNAlien سبز می‌شود، RMB را نگه دارید. حملهٔ فیزیکی شارژ تولید نمی‌کند؛ فقط پرتابهٔ انرژی در حالت Shield شارژ برمی‌گرداند. در فرم بن شارژ با نرخ ۱۸ واحد بر ثانیه بازیابی می‌شود.

---

## تست‌ها بدون Unity

از ریشهٔ مخزن:

```bash
python3 -m unittest discover -s tools -p "test_*.py" -v
python3 tools/generate_city_layout.py --check
python3 tools/generate_unity_meta.py --check
```

این تست‌ها صحت deterministic بودن شهر، فاصلهٔ Spawnها، برخورد نداشتن با ساختمان/جاده، تطابق تعداد دشمن با tuning، بودجهٔ blockout، GUID منحصربه‌فرد `.meta`، مرزبندی Assembly و قرارداد Build/Preview و intake/licence/rig/clip فاز ۳ را بررسی می‌کنند. Gate واقعی FBX با Blender نیز در [`docs/PHASE_THREE_CHARACTERS.md`](docs/PHASE_THREE_CHARACTERS.md) آمده است.

برای بازتولید فایل‌ها (در حالت عادی لازم نیست):

```bash
python3 tools/generate_city_layout.py
python3 tools/generate_unity_meta.py
```

Syntax gate اختیاری C#:

```bash
python3 -m pip install -r tools/requirements-validation.txt
python3 tools/check_csharp_syntax.py
```

> Tree-sitter فقط syntax را می‌خواند؛ جایگزین C# compiler یا Unity API validation نیست.

### تست‌های داخل Unity

```text
Window → General → Test Runner → EditMode → Run All
```

**۳۲ تست EditMode** نوشته شده‌اند: ۱۷ فاز صفر، ۵ فاز ۲ و ۱۰ فاز ۳ برای locomotion/release timing/clip roles/socket metric scale/Catalog و finite-input guards. **۵ تست PlayMode** نیز procedural tick، Humanoid PlayableGraph/root lock/Tentacle stability، Beam ray/damage از Muzzle پس از Tick، انتشار/لغو حملهٔ DNAlien و LOS، و boot هر دو دنیای Phase Zero و NYC را پوشش می‌دهند. اجرای موفق همه باید روی Editor شما ثبت شود؛ تست imported بدون Catalog محلی به‌صورت شفاف Ignore می‌شود و برای پذیرش pack باید فعال باشد. سه تست procedural/همگام‌سازی بدون Catalog هم اجرا می‌شوند.

CLI ویندوز (ابتدا setup در clone تازه؛ `-quit` را به فرمان‌های Test Runner اضافه نکنید):

```powershell
New-Item -ItemType Directory -Force .\Logs | Out-Null
$Unity = "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe"
& $Unity -batchmode -projectPath "$PWD" -quit `
  -executeMethod Ben10.PhaseZero.Editor.PhaseZeroProjectSetup.CreateOrRepairBatch `
  -logFile "$PWD\Logs\setup.log"
& $Unity -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode `
  -testResults "$PWD\Logs\editmode-results.xml" -logFile "$PWD\Logs\editmode.log"
& $Unity -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode `
  -testResults "$PWD\Logs\playmode-results.xml" -logFile "$PWD\Logs\playmode.log"
```

---

## پیش‌نمایش آزمایشی مرورگر

این پیش‌نمایش برای تست سریع حلقهٔ گیم‌پلی است؛ **موتور اصلی و بیلد انتشار Unity است**.

```bash
cd preview
npm ci
npm test
npm run dev -- --host 0.0.0.0 --port 5173
```

سپس `http://localhost:5173` (گیم‌پلی فاز صفر) یا `http://localhost:5173/nyc.html` (NYC Explorer دادهٔ واقعی) را باز کنید. در محیط Arena، پیش‌نمایش زنده روی پورت `5173` نمایش داده می‌شود و از HUD فاز صفر هم دکمهٔ `فاز ۲` به Explorer می‌رود.

Build استاتیک:

```bash
npm run build
npm run preview -- --host 0.0.0.0 --port 5173
```

- `F3` آمار GPU/draw call را نشان می‌دهد.
- از Pause می‌توانید کیفیت `Low / Medium / High` را عوض کنید.
- پیش‌نمایش به keyboard و mouse نیاز دارد و touch controller ندارد. اگر iframe اجازهٔ Pointer Lock ندهد، ماوس را روی تصویر نگه دارید و بکشید؛ LMB/RMB همان قابلیت‌ها را حفظ می‌کنند.
- Vite دو JSON فاز صفر و payloadهای نمونهٔ NYC را مستقیم از همان `Assets/` سرو و در build وب کپی می‌کند؛ نسخهٔ دوم و جداافتاده‌ای در source preview وجود ندارد. خروجی بزرگ `data/nyc/` عمداً وارد build وب عمومی نمی‌شود.
- FPS مرورگر روی SwiftShader/سرور مجازی معیار سخت‌افزار شما نیست.

---

## ساخت EXE ویندوز

### از Editor

```text
Ben10 → Phase Zero → Build Windows x64 (Mono + LZ4HC)
```

### از PowerShell

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\build_windows.ps1 -Zip
```

اگر Unity در مسیر دیگری است:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\build_windows.ps1 `
  -UnityExe "D:\Unity\6000.3.30f1\Editor\Unity.exe" `
  -OutputPath "D:\Ben10Builds\Windows\Ben10-PhaseZero.exe" -Zip
```

خروجی پیش‌فرض:

- `Builds/Windows/Ben10-PhaseZero.exe`
- `Builds/Windows/Ben10-PhaseZero_Data/` — **برای اجرا کنار EXE لازم است**
- `Builds/Windows/phase-zero-build-report.json`
- `Builds/Windows/CHARACTER_ATTRIBUTION.txt` — فقط وقتی حداقل یک شخصیت importشده فعال باشد
- `Builds/Logs/windows-build-YYYYMMDD-HHMMSS.log`
- با `-Zip`: یک آرشیو کامل شامل EXE، پوشهٔ Data و فایل‌های لازم، بدون PDB/DoNotShip

پیش از Build، pack محلی تأییدشده در صورت تغییر plan به‌روز و اعتبارسنجی می‌شود؛ بدون plan/Catalog، fallback procedural حفظ می‌شود. Phase Zero اولین scene است و sceneهای فعال دیگر از جمله NYC نیز در build می‌آیند. اسکریپت علاوه بر گزارش Unity، حجم واقعی payload روی دیسک را می‌سنجد و اگر به **۵ GiB** برسد خطا می‌دهد. عدد رسمی حجم و حجم pack شخصیت فقط پس از Build ویندوز قابل تأیید است.

---

## اعتبارسنجی روی RTX 4060 / 16 GB RAM

هدف آزمایشی **1080p / 60 FPS** است، نه تضمین FPS پیش از profiling. مدل دقیق Ryzen 7 و Laptop/Desktop بودن RTX 4060 هنوز مشخص نیست.

1. Driver پایدار NVIDIA و آخرین Patch مجاز Windows را داشته باشید.
2. ابتدا بازی را در `1600×900` و سپس `1920×1080` اجرا کنید و `F3` را باز کنید.
3. هر سناریو را ۶۰ ثانیه تست کنید:
   - نبرد زمینی هر سه DNAlien + Beam/Shield هم‌زمان؛
   - پرواز با `Shift` در مسیر اصلی شهر؛
   - ارتفاع ۱۰۰–۱۴۰ متر با نگاه به مرکز و skyline؛
   - ۱۰ دقیقه اجرا و حداقل پنج بار Restart برای بررسی leak/کرش.
4. GPU/VRAM، میانگین FPS و frame time را یادداشت کنید. `Win+G` برای FPS داخلی ویندوز یا CapFrameX رایگان برای 1% low کافی است.
5. اگر 1080p زیر هدف بود، به‌ترتیب این موارد را در `PhaseZeroURP.asset` تست کنید:
   - `Render Scale`: `0.85`، سپس در صورت نیاز `0.75`؛
   - `Shadow Distance`: `85 → 65` متر؛
   - `MSAA`: `2x → Disabled` (FXAA دوربین فعال می‌ماند).
6. قالب گزارش آماده و تمام مراحل Functional/Build/Performance در [`docs/UNITY_VALIDATION.md`](docs/UNITY_VALIDATION.md) هستند.

### ارسال لاگ برای ادامهٔ توسعه

در صورت خطا این فایل‌ها را در گفت‌وگو ضمیمه کنید:

- Console خطای قرمز به‌همراه چند خط قبل و بعد، یا `%LOCALAPPDATA%\Unity\Editor\Editor.log`
- در تست EXE: `%LOCALAPPDATA%\Phase Zero Fan Project\Ben 10 - Times Square Signal\Player.log`
- در Build: جدیدترین فایل `Builds/Logs/windows-build-*.log` و `phase-zero-build-report.json`
- در تست‌ها: `Logs/editmode.log` و `Logs/editmode-results.xml`
- یک عکس از `F3` و مشخصات دقیق CPU/GPU لپ‌تاپ یا دسکتاپ

هیچ فایل یا حساب کاربری بدون درخواست شما آپلود نمی‌شود.

---

## فضای SSD با بودجهٔ توسعهٔ محدود

- **۵ GB** بودجهٔ *بازی نصب‌شدهٔ نهایی* است؛ فضای لازم Unity، Library، Blender و فایل‌های خام جداست.
- اگر فقط ۲۰ GB روی SSD آزاد است، فاز صفر سبک است، اما ۱۰–۱۲ GB فضای آزاد برای Windows/Pagefile حفظ کنید.
- برای مرحلهٔ شهر واقعی روی یک درایو، حداقل **۳۵–۴۰ GB آزاد** (۶۰ GB راحت‌تر) توصیه می‌شود.
- اگر درایو دوم دارید، Unity Editor، `RawAssets/`، Blender cache و `Builds/` را آنجا نگه دارید؛ در غیر این صورت ماژول‌های اضافی Unity و WebGL/Mobile Build Support را نصب نکنید.
- `RawAssets/` و `Builds/` در Git ignore هستند.

---

## ساختار مخزن

```text
Assets/
  Resources/PhaseZero/       tuning.json + city_layout.json (منبع مشترک)
  Scripts/Core/              State، Rules، Bootstrap، Asset cache، Audio، Game flow
  Scripts/World/             MeshBuilder، شهر batch‌شده و PhaseTwo streamer/schema
  StreamingAssets/PhaseTwo/  نمونهٔ ۱۰ ساختمان + ۱۹ خیابان واقعی و ۱۶ mesh باینری
  Scripts/Characters/        Contract، procedural rigs، Playables، Catalog/Factory و Animation Lab
  Scripts/Player/            Motor، Camera، Abilities
  Scripts/Combat/            Health، Projectile، DNAlien AI، VFX
  Scripts/Mission/           Beacon
  Scripts/UI/                HUD و Menuها
  Scripts/Editor/            Setup، Windows Build، NYC و staged Character Importer
  Shaders/                   Energy و Crystal Shield برای URP
  Tests/EditMode/            ۳۲ تست NUnit (۱۷ Phase Zero + ۵ Phase Two + ۱۰ Phase Three)
  Tests/PlayMode/            ۵ تست runtime برای procedural/Playables، socket timing و Phase Zero + NYC
Packages/manifest.json       Pin پکیج‌ها
ProjectSettings/             نسخهٔ Editor و تنظیمات اولیهٔ متنی
preview/                     گیم‌پلی و NYC Explorer در Three.js + ۱۷ تست Vitest
tools/                       Generator، تست‌ها، metadata، کامپایلر NYC و Build script
docs/PHASE_TWO_NYC_PIPELINE.md  دانلود bbox، preset تایمز/Manhattan، Unity و Blender
docs/PHASE_THREE_CHARACTERS.md  Intake حقوقی/FBX، Blender audit، Humanoid و Animation Lab
RawAssets/Characters/        Pack محلی ignoreشده؛ بدون آن procedural fallback فعال است
```

---

## نقشهٔ راه پس از فاز صفر و پایهٔ فاز ۲

1. **شخصیت و انیمیشن — فاز ۳ فعلی:** intake/licence، Blender rig/clip gate، Humanoid Playables، importer و fallback مستقل پیاده شده‌اند؛ گام پذیرش، اجرای Unity/PlayMode و تأمین asset نهایی مجاز است. هیچ مدل Sketchfab بدون مجوز صریح و ثبت نویسنده/تغییرات استفاده نمی‌شود و چهرهٔ بازیگر واقعی روی بن ممنوع است.
2. **Fasttrack و Swampfire — گام بعدی شخصیت‌ها:** پس از پایدار شدن locomotion/combat مشترک فاز ۳ روی Unity و وجود مدل/انیمیشن مجاز.
3. **تکمیل مقیاس شهر واقعی با $0:** اجرای preset تایمز اسکوئر 900 متر، DEM/coastline و سپس profiling پیش از کل Manhattan؛ پایپ‌لاین `5zhs-2jue` + `inkn-q76z` در راهنمای فاز ۲ حفظ شده است.
4. **کیفیت تصویر:** نور dusk/night، Lightmap + Light Probe، Reflection Probe، SSAO/Bloom متعادل، Shader Graph rim light، Fake Interiors FREE پس از تست سازگاری، LOD و streaming.
5. **بهینه‌سازی و سپس شخصیت‌های سنگین‌تر:** Humungousaur و Ultimate Swampfire فقط پس از profiling CPU/GPU/VRAM.

### بودجهٔ کاری انتشار نهایی (هدف داخلی ۴–۴٫۵ GB، سقف ۵ GB)

| بخش | سقف کاری |
|---|---:|
| Engine / Code / Shaders | 0.35 GB |
| City meshes / LOD / Collision | 1.15 GB |
| Textures / Lightmaps / Probes | 1.20 GB |
| Characters / Shared animation | 0.75 GB |
| Audio / Music / VFX / UI | 0.65 GB |
| ذخیره | 0.90 GB |

برای کنترل حجم از atlas و material مشترک، GPU instancing، BC7/BC5 متناسب با محتوا، packed masks، Humanoid clip مشترک، موسیقی Streaming Vorbis و SFX مونو، تبدیل درون‌موتور، Mono stripping و Release LZ4HC استفاده می‌شود. LOD/streaming عمدتاً RAM/VRAM را کم می‌کند و به‌تنهایی حجم دیسک را کم نمی‌کند.

## حقوق و انتشار Fan Game

Ben 10 و شخصیت‌های آن متعلق به صاحبان حقوق‌شان هستند. رایگان/غیرتجاری بودن به‌خودی‌خود مجوز IP یا مصونیت از Takedown ایجاد نمی‌کند. این پروژه هیچ صدا، لوگو، mesh یا texture استخراج‌شده از بازی/سریال رسمی را شامل نمی‌شود. منشأ و licence تمام Assetهای آینده باید در `RawAssets/README.md`، [`docs/ASSET_PROVENANCE.md`](docs/ASSET_PROVENANCE.md) و credits ثبت شود؛ دانلودهای account-gated و تأیید شرط استفادهٔ آن‌ها بر عهدهٔ کاربر است.
