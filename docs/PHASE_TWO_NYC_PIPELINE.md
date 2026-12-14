# فاز ۲ — NYC Data Pipeline و Explorer آزمایشی

این فاز یک **پایپ‌لاین مستقل و آزمایشی دادهٔ واقعی نیویورک** است؛ صحنهٔ قابل‌بازیِ deterministic فاز صفر به‌عنوان حالت پیش‌فرض حفظ شده است. نمونهٔ ثبت‌شده فقط یک تست کوچک و عمداً ناقص از Times Square است، **نه تمام میدان و نه Manhattan کامل**.

## منابع و معیار صحت

| منبع اصلی | Dataset ID | استفاده |
|---|---|---|
| NYC OTI Building Footprints | `5zhs-2jue` | Footprint، `DOITT_ID`، `HEIGHT_ROOF`، `GROUND_ELEVATION`، BIN/BBL |
| NYC CSCL Centerline | `inkn-q76z` | محور خیابان، `PHYSICALID`، `ST_WIDTH` پُردست‌کاری در feet، نوع و جهت تردد |
| NYC 3D Building Model 2014 (اختیاری/آینده) | `tnru-abg2` | bulk CityGML/Multipatch؛ LOD2 فقط برای برخی landmarkها، نه SODA rows |

- projection دقیقاً `WGS84 → ECEF → local ENU` و سپس چرخش `29°` شبکهٔ Manhattan است؛ scale و Web Mercator وارد اندازه‌های هندسی نمی‌شوند.
- تبدیل feet به متر دقیقاً `0.3048` است. مثال تست‌شده: Lyceum Theatre با `99.56 ft` به `30.345888 m` می‌رسد.
- `HEIGHT_ROOF` ارتفاع **روی زمین محلی** است، نه AMSL. ارتفاع‌ها از یکدیگر با datum سطح خیابان NAVD88-relative تفریق می‌شوند.
- Polygon/MultiPolygon با Shapely تعمیر، hole با Earcut مثلث‌بندی، wall extrude و سقف flat ساخته می‌شود. CSCL buffer و intersections از هندسهٔ Shapely استفاده می‌کنند.
- فایل `PROVENANCE.json` هر fixture SHA-256، URL، date، dataset ID و `complete_official_extract=false` را ثبت می‌کند. `ATTRIBUTION.txt` کنار خروجی Unity هم قرار می‌گیرد.

## نمونهٔ Commit شده

`Assets/StreamingAssets/PhaseTwo/times-square-sample/` از fixture کوچک `tools/phase2/fixtures/` ساخته می‌شود:

- **۱۰ ساختمان واقعی** از ۶۰ ساختمان polygon نمونه (انتخاب قطعی ۱۰ ID کوچک‌تر؛ بنابراین صراحتاً ناقص است)؛
- **۱۹ سگمنت واقعی CSCL**، ۴ tile در ۲۸۰×۲۸۰ متر، ۴۴۸ مثلث LOD0 و ۲۶۰ مثلث در all-LOD1 شامل جاده‌ها؛
- **۱۶ فایل باینری** (`4× lod0/lod1/collision/surface`)، حجم mesh دقیقاً **۵۶٬۶۶۸ بایت (۵۵٫۳ KiB)**، CRC32 + SHA-256 و manifest قطعی؛
- ارتفاع missing به‌صورت صریح `height_estimated=true` و مقدار پیش‌فرض `20 ft` علامت می‌خورد؛ عرض null CSCL هم fallback دارد و شمارش می‌شود؛
- Spawn مأموریت و ۳ نقطهٔ DNAlien از centerline رسمی استخراج می‌شوند؛ اگر bbox محل مناسب نداشته باشد کامپایلر خطا می‌دهد و مختصات ساختگی نمی‌سازد.

### بازتولید و بررسی

```bash
python3 -m pip install -r tools/requirements-phase2.txt
python3 -m tools.phase2.build_city \
  --config tools/phase2/config/times-square-sample.json \
  --buildings tools/phase2/fixtures/times_square_buildings.geojson \
  --streets tools/phase2/fixtures/times_square_streets.geojson \
  --output Assets/StreamingAssets/PhaseTwo/times-square-sample

python3 -m tools.phase2.build_city \
  --config tools/phase2/config/times-square-sample.json \
  --output Assets/StreamingAssets/PhaseTwo/times-square-sample --check
```

`--check` هیچ فایلی را نمی‌نویسد؛ manifest، hash، اندازه، triangle/vertex count، collision و metadata را دوباره بررسی می‌کند.

## Times Square واقعی‌تر یا bbox دلخواه

نیاز به Python 3.10+ و دسترسی عادی اینترنت به `data.cityofnewyork.us` است. Sandbox فعلی به این host اجازهٔ outbound نمی‌دهد؛ بنابراین دانلود زندهٔ HTTP اینجا اجرا نشده و pagination آن با پاسخ‌های SODA mock تست شده است.

```powershell
# PowerShell، از ریشهٔ Ben10؛ خروجی و cache در Git ignore هستند.
python -m tools.phase2.build_city `
  --config tools/phase2/config/times-square.json `
  --output data\nyc\build\times-square `
  --cache data\nyc\cache

# بررسی کامل و انتقال اتمیک به پوشهٔ مصرفی Unity/Explorer:
python -m tools.phase2.sync_region `
  --input data\nyc\build\times-square `
  --name times-square
```

برای bbox دلخواه یک config مطابق نمونه‌ها بسازید و `south/west/north/east` را در WGS84 بدهید. Downloader با SODA `$where=intersects(...)` صفحه‌بندی می‌کند و هر query را با URL و SHA-256 cache می‌کند؛ اجرای دوم offline هم از cache کار می‌کند. متغیر محیطی اختیاری `NYC_APP_TOKEN` برای quota بالاتر پشتیبانی می‌شود.

برای کل جزیره:

```powershell
python -m tools.phase2.build_city `
  --config tools/phase2/config/manhattan.json `
  --output data\nyc\build\manhattan `
  --cache data\nyc\cache
```

**کل Manhattan هنوز کامپایل نشده است.** preset آن برای توسعهٔ مقیاس است و coastline mask/terrain DEM ندارد؛ ساختمان جزیره‌ها یا ساحل‌ها را حذف نمی‌کند. پیش از انتخاب کل Manhattan، ابتدا Times Square را از نظر RAM، زمان کامپایل، tile count و FPS بررسی کنید. بودجهٔ provisional شهر نهایی `1.15 GB` است؛ `sync_region.py` در صورت عبور از آن هشدار می‌دهد. کلمان بودجهٔ بازی نصب‌شده `<5 GiB` است، نه فضای cache خام.

## Unity: صحنهٔ آزمایشی

پس از اولین import:

```text
Ben10 → Phase Two (Experimental) → Open NYC Sample Scene
Ben10 → Phase Two (Experimental) → Create Scene For Compiled Region...
Ben10 → Phase Two (Experimental) → Validate NYC Sample Payloads
```

صحنهٔ نمونه مستقیماً همان payloadهای commit‌شده در `StreamingAssets` را می‌خواند و بدون اجرای پایتون کار می‌کند. برای خروجی بزرگ‌تر پس از `sync_region.py`، منوی `Create Scene For Compiled Region...` را اجرا و پوشهٔ `Assets/StreamingAssets/PhaseTwo/times-square` را انتخاب کنید؛ یا روی Component `PhaseTwoBootstrap` مقدار `World → Region Folder` را به `PhaseTwo/times-square` بگذارید. هر دو صحنه در Build Settings حفظ می‌شوند؛ **فاز صفر صحنهٔ اول/پیش‌فرض می‌ماند**.

Runtime باینری‌ها را async می‌خواند، hash/CRC را اعتبارسنجی، سپس Meshها را روی main thread می‌سازد. جاده‌ها جدا از ساختمان‌ها render می‌شوند، shadow cast نمی‌کنند و `MeshCollider` مستقل دارند. LOD0، Hero Override، LOD1، simplified collision و culling radius از manifest خوانده می‌شوند. شخصیت، DNAlien و HUD از همان `IPlayableCity` مشترک با فاز صفر استفاده می‌کنند.

### محدودیت‌های فعلی runtime

- این صحنه **Playable City آزمایشی** است، نه شبیه‌ساز ترافیک/عابر؛ collision برای جاده و ساختمان ساده است.
- زمین flat است، خطوط مترو/زیرزمین حذف می‌شوند و ارتفاع جزئی sidewalk از DEM واقعی نیست.
- مصالح facade/roof procedural و طبق‌بندی‌شده‌اند، نه texture واقعی هر ساختمان؛ بام‌ها flat هستند.
- ساختمان‌هایی که مرز tile را قطع می‌کنند با کسر بسیار کوچک وارد tile هستند و collision simplification می‌تواند جزئیات داخلی را حذف کند.
- streaming بزرگ Manhattan، streaming threshold روی 22 km، memory pressure و 1080p/60 روی RTX 4060 هنوز نیازمند تست کاربر هستند.

## Blender → glTF → Hero Tile (اختیاری)

Blender 4.2+ (تست واقعی headless با `4.5.17 LTS`):

```powershell
# ۱) tile اصلی را به Blender ببرید و .blend/.glb پایه بسازید:
blender -b --python tools\phase2\blender_tile_bridge.py -- `
  to-blender --region Assets\StreamingAssets\PhaseTwo\times-square-sample `
  --tile t_0_0 --output-dir data\blender\t_0_0 --save-blend

# ۲) t_0_0.blend را در Blender باز و مدل دقیق را روی همان origin ادیت کنید.
# محورها و مقیاس را عوض نکنید؛ materials با نام‌های P2_00..P2_08 حفظ شوند.

# ۳) .blend را دوباره از CLI به Unity و GLB برگردانید:
blender -b data\blender\t_0_0\t_0_0.blend `
  --python tools\phase2\blender_tile_bridge.py -- `
  to-unity --output-dir data\blender\t_0_0

# ۴) ثبت اتمیک hero؛ collision و LOD1 نقشه‌برداری‌شده دست‌نخورده می‌مانند:
python -m tools.phase2.register_hero `
  --region Assets\StreamingAssets\PhaseTwo\times-square-sample `
  --tile t_0_0 --mesh data\blender\t_0_0\t_0_0.hero.b10mesh
```

برای حذف Hero همان دستور را با `--remove` اجرا کنید. `t_0_0.hero.glb` فایل interchange قابل‌بازدید در glTF viewer است؛ Unity mesh باینری `B10P2MSH` را مستقیم می‌خواند تا dependency پلاگین glTF نداشته باشد.

Gate خودکار هندسه:

```powershell
blender -b --python tools\phase2\validate_blender_roundtrip.py -- `
  --region Assets\StreamingAssets\PhaseTwo\times-square-sample --tile t_0_0
```

نتیجهٔ واقعی Sandbox: 228 مثلث مبدأ حفظ شد، یک rooftop unit ادیت شده 240 مثلث تولید کرد، `.blend` دوباره باز شد، `.glb` دوباره import شد، خطای bounds **0.0 m** بود و ثبت Hero با `verify_output` پاس شد. این یک تست **geometry/interchange بدون GPU render** است؛ ظاهر PBR در Blender/Unity باید جداگانه دیده شود.

## NYC Explorer در مرورگر

از مسیر `/nyc.html` در همان Vite preview وارد شوید؛ صفحهٔ اصلی فاز صفر هم دکمهٔ ورود دارد.

- نمای هوایی و خیابانی، پرواز WASD و drag، انتخاب tile، AUTO/forced LOD، wireframe و label DOITT_ID؛
- فهرست ۱۰ ساختمان رسمی و Focus، نمایش ارتفاع واقعی/تخمینی و ID هر tile؛
- اعتبارسنجی تمام ۱۶ فایل با CRC32/SHA-256 و شمارش مثلث پیش از نمایش؛
- برای خروجی بزرگ sync‌شده: `nyc.html?region=times-square` یا `?region=manhattan`. مرورگر فقط برای fixture کوچک مناسب است و کل Manhattan را به‌عنوان viewer توصیه نمی‌کند؛ بازی اصلی Unity است.

## داده‌ها و حقوق

- آدرس دقیق query و شرایط NYC Open Data در `tools/phase2/fixtures/PROVENANCE.json`، `manifest.json` و `ATTRIBUTION.txt` ثبت شده‌اند. Attribution هنگام انتشار حفظ شود.
- OpenStreetMap فعلاً در کامپایلر استفاده نشده است؛ افزودن props از OSM نیازمند ODbL attribution/share-alike analysis است.
- مدل 2014 `tnru-abg2` هنوز import نشده؛ برای ارتقای بام landmarkها در مرحلهٔ بعد بررسی می‌شود.
- هیچ هندسهٔ synthetic به‌عنوان Manhattan نقشه‌برداری‌شده معرفی نمی‌شود؛ blockout فاز صفر کاملاً جدا است.
