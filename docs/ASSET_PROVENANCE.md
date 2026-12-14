# Asset Provenance & Rights Register

این دفتر قبل از وارد کردن هر فایل بیرونی به `Assets/` تکمیل می‌شود. **Phase Zero هیچ مدل، بافت، صدا، فونت یا کد Asset خارجیِ دانلودشده‌ای در بیلد Unity ندارد**؛ شهر، شخصیت‌های موقت، بافت‌ها و صداها procedural هستند. `LegacyRuntime.ttf` فقط font داخلی Editor/Runtime یونیتی است و جداگانه توزیع نمی‌شود. **Phase Two Experimental فقط دادهٔ جغرافیایی رسمی NYC Open Data زیر را کامپایل می‌کند** و مدل/بافت آماده ندارد؛ مصالح mesh همچنان procedural هستند.

## داده‌های تأییدشدهٔ Phase Two

| Asset ID / مسیر | Author / Source / Licence | تاریخ و اثبات | تغییرات و شرط استفاده |
|---|---|---|---|
| `tools/phase2/fixtures/times_square_buildings.geojson` → `StreamingAssets/PhaseTwo/...` | NYC Office of Technology and Innovation، [Building Footprints `5zhs-2jue`](https://data.cityofnewyork.us/api/views/5zhs-2jue)، [NYC Open Data Terms](https://opendata.cityofnewyork.us/overview/#termsofuse) | 2026-12-12؛ URL، query، اندازه و SHA-256 در `PROVENANCE.json` و `manifest.json` | ۱۰ Feature واقعی؛ WGS84→ECEF→ENU، feet→m، repair/Earcut/extrusion؛ attribution NYC OTI حفظ شود |
| `tools/phase2/fixtures/times_square_streets.geojson` → surface/collision meshes | NYC Department of City Planning / DoITT، [CSCL `inkn-q76z`](https://data.cityofnewyork.us/api/views/inkn-q76z)، همان Terms | 2026-12-12؛ URL و SHA-256 در همان provenance | ۱۹ Feature واقعی؛ buffer بر اساس feet، طبق‌بندی نوع و تولید spawn؛ attribution حفظ شود |

هر خروجی `ATTRIBUTION.txt` همراه دارد. این داده‌ها بدون نشان رسمی endorsement منتشر شوند و accuracy/completeness آن‌ها برای استفادهٔ حیاتی تضمین نیست. `complete_official_extract=false` در نمونه باید حفظ شود مگر extract کامل واقعاً تأیید شود.

## وضعیت حقوقی Phase Three — Characters & Animation

**هیچ FBX، texture یا animation دانلودشدهٔ third-party تاکنون Approved یا وارد build نشده است.** شخصیت‌های پیش‌فرض همچنان procedural و original هستند. `tools/phase3/generate_synthetic_pack.py` یک fixture کاملاً سینتتیک از primitiveهای Blender برای تست pipeline تولید می‌کند (CC0، بدون چهرهٔ بازیگر یا mesh رسمی)؛ خروجی آن موقت و جایگزین مدل هنری نهایی نیست.

پذیرش هر pack محلی از `tools/phase3/character_pack.example.json` و validator عبور می‌کند. plan معتبر، exact SHA-256 منابع، مجوزهای allowlistشده، اجازهٔ packaged-game/modification، وضعیت `raw_redistribution_allowed`، نبود likeness بازیگر و متن attribution را ثبت می‌کند و `RawAssets/Characters/ATTRIBUTION.txt` می‌سازد. Unity فقط plan تأییدشده را stage می‌کند و همان notices را در صورت وجود شخصیت importشده به `CHARACTER_ATTRIBUTION.txt` کنار EXE کپی می‌کند. دستور کامل در [`PHASE_THREE_CHARACTERS.md`](PHASE_THREE_CHARACTERS.md) است.

| Pack / Asset فعال در Git | وضعیت | ثبت |
|---|---|---|
| هیچ‌کدام — procedural Ben / Chromastone / DNAlien | Original fallback فعال | نیازی به attribution خارجی ندارد |

## قانون پذیرش

1. URL صفحهٔ اصلی، نویسنده، licence دقیق و تاریخ دانلود ثبت شود.
2. فایل واقعاً قابل دانلود و محتوای داخل آرشیو بررسی شود؛ برچسب روی thumbnail کافی نیست.
3. اجازهٔ استفاده در **بازی بسته‌شدهٔ رایگان/غیرتجاری** و اجازهٔ modification مشخص باشد.
4. مجوز redistribution فایل خام با استفاده داخل بازی یکی نیست؛ فایل خام در `RawAssets/` و خارج از انتشار می‌ماند مگر licence صریحاً اجازه دهد.
5. Attribution / licence text در صفحهٔ Credits و کنار Asset نگهداری شود.
6. مدل Ben 10 حتی با CC uploader، حقوق IP صاحبان Ben 10 را منتقل نمی‌کند؛ خطر Takedown همچنان وجود دارد.
7. Asset استخراج‌شده از بازی/سریال، صدای رسمی، logo رسمی یا چهرهٔ بازیگر واقعی بدون اجازه استفاده نمی‌شود.

## الگوی ثبت هر Asset

```text
Asset ID / local path:
Title:
Author / rightsholder:
Source URL:
Direct file / version / hash (SHA-256):
Download date:
Licence + licence URL:
Commercial / noncommercial / packaged-game use allowed:
Raw redistribution allowed:
Required attribution (exact text):
Modifications (retopo / rig / head replacement / atlas / resize):
Third-party notices inside archive:
Reviewer + verification date:
Status: Candidate / Approved / Rejected / Removed
```

## Leadهای مرحلهٔ بعد — هنوز Approved نیستند

این جدول فقط لیست بررسی است؛ دانلود، licence فایل، rig و clip همه باید پیش از استفاده تأیید شوند.

| Candidate | نویسنده/منبع | وضعیت و نکته |
|---|---|---|
| [Alien Force Chromastone](https://sketchfab.com/3d-models/ben-10-alien-force-chromastone-d86e96899fc44ada9f173ae98f2999fb) | alnmathew / Sketchfab | صفحه حدود 41.1k tris و rigged FBX/2K را ادعا می‌کند؛ licence/فایل/clip هنوز تأیید نشده |
| [Alien Force DNAliens](https://sketchfab.com/3d-models/ben-10-alien-force-dnaliens-d9d9e9ad2fd44f2fafe0e450ec8bab87) | alnmathew / Sketchfab | حدود 25.8k tris؛ بررسی rig/clip/licence لازم |
| [Alien Force Ben](https://sketchfab.com/3d-models/ben-10-alien-force-ben-tennyson-2237083da3b4427284d1e1fa90aff3d6) | alnmathew / Sketchfab | حدود 119.2k tris؛ دارای شباهت به Timothée Chalamet — **در وضعیت فعلی Rejected است**؛ فقط یک سر original بدون likeness و بررسی مجدد کل حقوق/topology می‌تواند candidate تازه بسازد |
| [Tetra Ultimatrix](https://sketchfab.com/3d-models/ultimatrix-23c88f8090664559be03a4ec4c236130) | Sketchfab | در بررسی اولیه CC BY و حدود 24.3k tris ثبت شده؛ شرایط صفحه و فایل دوباره چک شود |
| [Swampfire](https://sketchfab.com/3d-models/swampfire-ben-10-380bdca317dd4abf8c8921507e40a474) | kimni88 / Sketchfab | provisional، حدود 6.6k tris؛ مؤلف/مجوز/rig تثبیت نشده |
| [Fasttrack](https://sketchfab.com/3d-models/fasttrack-ben-10-17240948cacf4c449edc1b94c7ea8b19) | kimni88 / Sketchfab | provisional، حدود 10.3k tris؛ مؤلف/مجوز/rig تثبیت نشده |
| [Ultimate Swampfire](https://sketchfab.com/3d-models/ultimate-swampfire-ben-10-rigged-8f448a8a66bb43e48737a59937d50618) | kimni88 / Sketchfab | provisional؛ بعد از profiling و تأیید کامل حقوق |

## منابع عمومی برای مراحل بعد

- **OpenGeoWorld:** [وب‌سایت](https://urbangeoanalytics.com/opengeoworld/) / [مخزن MIT](https://github.com/perezjoan/opengeoworld). Licence کد مخزن با licence دادهٔ خروجی یکی نیست؛ منبع هر tile ثبت شود.
- **NYC 3D Building Model:** [NYC Open Data — `tnru-abg2`](https://data.cityofnewyork.us/City-Government/3-D-Building-Model/tnru-abg2). مدل یک‌بارهٔ 2014 عمدتاً LOD1/1.5 و حدود ۱۰۰ landmark دارای جزئیات LOD2؛ bulk download است، نه SODA rows. هنوز وارد پروژه نشده و attribution/نسخه پیش از استفاده ثبت شود.
- **NYC Building Footprints + CSCL:** برای فاز ۲ تأیید و استفاده شده‌اند؛ ردیف دقیق و hash در جدول بالا/فایل provenance. پکیج‌های Python `shapely` و `mapbox-earcut` ابزار build-time هستند و به‌صورت source وارد بازی نمی‌شوند؛ notices آن‌ها هنگام توزیع خود ابزار حفظ شود.
- **Blender `bpy` validation:** فقط ابزار تست خارجی headless در Sandbox است و وارد مخزن یا بازی نمی‌شود؛ gate هندسی فاز ۲ و gate سینتتیک FBX شخصیت‌های فاز ۳ با `4.5.17 LTS` اجرا شده‌اند.
- **OpenStreetMap:** دادهٔ ODbL و attribution لازم دارد؛ ترکیب/انتشار دادهٔ مشتق باید از نظر ODbL بررسی شود.
- **Poly Haven / ambientCG / Quaternius:** منابع CC0 مناسب HDRI، PBR و placeholder؛ صفحهٔ licence و نسخهٔ فایل باز هم ثبت شود.
- **Mixamo:** استفاده در packaged game و Humanoid animation طبق FAQ مجاز است، redistribution فایل خام مجاز نیست؛ نیازمند حساب Adobe است.
- **Unity Starter Assets / Fake Interiors FREE:** رایگان بودن به معنای CC0 نیست؛ Asset Store EULA و سازگاری نسخه قبل از ادغام بررسی شود. در فاز صفر استفاده نشده‌اند.
- **Cesium ion / Google Photorealistic 3D Tiles:** fallback مربوط به UE و دارای attribution/quota/cache restrictions؛ برای فاز فعلی استفاده نشده و cache دائمی برای بازی آفلاین فرض نشود.

## Web preview dependencies

پیش‌نمایش جداگانه از npm packages با licenceهای خودشان (`three`, `vite`, `vitest`) استفاده می‌کند. Lockfile در `preview/package-lock.json` نسخه‌ها را ثابت می‌کند. این dependencies وارد EXE یونیتی نمی‌شوند؛ اگر پیش‌نمایش وب منتشر شود، notices لازم npm packages همراه آن نگهداری شوند.
