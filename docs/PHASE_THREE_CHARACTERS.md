# Phase Three — Character & Animation Intake / Retargeting

این سند مسیر امن ارتقای **Ben، Chromastone و DNAlien** را شرح می‌دهد. پروژه بدون هیچ فایل FBX خارجی همچنان با rigهای اصلی procedural اجرا می‌شود؛ pack محلی یک **opt-in** است و هیچ شخصیتی به‌اجبار حذف نمی‌شود.

> **مرز اعتبارسنجی:** تولید FBX سینتتیک original، Blender `4.5.17 LTS` audit، بررسی rest/bind rig و action curveها، و Python validator در Sandbox اجرا و PASS شده‌اند. **Unity ModelImporter/AvatarBuilder، کامپایل C#، PlayableGraph روی Humanoid واقعی، shader/GPU و PlayMode باید با Unity `6000.3.30f1` روی سیستم کاربر اجرا شوند.** fixture سینتتیک فقط ابزار تست است، نه مدل نهایی بازی.

## ۱. آنچه پیاده شده است

- `ICharacterVisual` مشترک برای rigهای procedural و FBX؛ `CharacterController` همچنان مرجع حرکت، برخورد، پرواز و root displacement است.
- PlayableGraph با:
  - blend متری `Idle / Walk / Run` از سرعت واقعی `CharacterController.velocity` با مرجع‌های `2.0 / 6.5 m/s`؛
  - حالت‌های `Jump / Fall / Flight / Death`؛
  - لایهٔ upper-body با `AvatarMask` برای `Melee / Beam / Shield / Spit / Hit` و اولویت Shield بر Beam؛
  - غیرفعال بودن `applyRootMotion` و `PlayableIK`، فعال بودن Foot IK در locomotion زمینی؛
  - `DirectorUpdateMode.Manual` و یک `Evaluate(dt)` در `Tick`؛ بنابراین Beam raycast/damage/VFX و انتشار projectile/damage حملهٔ DNAlien پس از Tick از **همان pose جاری Muzzle** استفاده می‌کنند؛
  - secondary motion برای استخوان‌های دارای `tentacle` یا `tendril` در نام، با restore کردن آخرین evaluated pose پیش از Evaluate تا wave فریم قبل تجمعی روی استخوان بدون curve اعمال نشود.
- قرارداد clip مستقل برای هر شخصیت:
  - همه: `idle, walk, run, jump, fall, hit, death`؛
  - Ben: `melee`؛
  - Chromastone: `flight, beam, shield`؛
  - DNAlien: `melee, spit`؛ برای `melee` و `spit` فیلد `release_time` اجباری است. حملهٔ فوری Ben از فریم ضربه شروع می‌شود و DNAlien همان clip را با windup بازی (پیش‌فرض `0.45 s`) همگام می‌کند.
- fallback مستقل به‌ازای هر ID. خرابی runtime یک prefab فقط همان شخصیت را به procedural برمی‌گرداند.
- importer تراکنشی Editor: بررسی مجدد SHA-256، ساخت/اعتبارسنجی Humanoid Avatar، slice کردن muscle clipها، URP material conversion، استخراج texture، BC7/BC5 برای Standalone، ساخت socket متری و verify کردن prefab ذخیره‌شده پیش از promote.
- ارتقای incremental: اگر plan فقط Ben را فعال کند، entry و attribution بقیه حفظ می‌شوند. dependencyهای بلااستفاده و نسخه‌های Retainedِ بدون ارجاع پاک می‌شوند.
- `RawAssets/` و `Assets/Generated/` در Git نیستند؛ build تازه بدون Catalog عمداً procedural است.

## ۲. قوانین حقوقی — پیش از دانلود یا import

قوانین [`ASSET_PROVENANCE.md`](ASSET_PROVENANCE.md) و [`RawAssets/README.md`](../RawAssets/README.md) الزامی‌اند:

1. هیچ mesh، texture، صدا، لوگو یا فایل استخراج‌شده از بازی/سریال رسمی مجاز نیست.
2. Ben نباید چهره/ likeness بازیگر واقعی داشته باشد. اگر candidate چنین شباهتی دارد، تا پیش از تعویض سر و ثبت `contains_actor_likeness: false` در نسخهٔ نهایی، رد می‌شود.
3. صفحهٔ منبع، نویسنده، نسخه/فایل، SHA-256، تاریخ دانلود، licence URL، notices داخل آرشیو، تغییرات و reviewer ثبت شود.
4. licence باید استفاده در **بازی بسته‌شدهٔ رایگان/غیرتجاری** و modification را اجازه دهد. allowlist محافظه‌کار:
   - `CC0-1.0`، `CC-BY-3.0`، `CC-BY-4.0`؛
   - `Mixamo-EULA`، `Unity-Asset-Store-EULA`، یا `Custom-Approved` فقط پس از بررسی واقعی متن شرایط.
   - `CC-BY-NC/ND` و licence ناشناخته در policy فعلی پذیرفته نمی‌شوند.
5. اجازهٔ ساخت بازی با اجازهٔ redistribution فایل خام فرق دارد. فایل‌های Mixamo و فایل‌های بدون اجازهٔ redistribution خام در `RawAssets/` می‌مانند و منتشر نمی‌شوند.
6. دانلود account-gated (Adobe Mixamo، Sketchfab، Unity Asset Store) و قبول Terms فقط توسط کاربر و با حساب خودش انجام می‌شود. هیچ credential در گفت‌وگو یا مخزن قرار ندهید.
7. مجوز uploader حقوق IP رسمی Ben 10 را منتقل نمی‌کند و خطر takedown را صفر نمی‌کند.

Validator خروجی `ATTRIBUTION.txt` می‌سازد. Unity آن را در Catalog نگه می‌دارد و Windows build در صورت وجود entry فعال، `CHARACTER_ATTRIBUTION.txt` را کنار EXE می‌گذارد. notices نسخه‌های قبلی ممکن است برای حفظ سابقه باقی بمانند.

## ۳. آماده‌سازی rig در Blender

1. فایل‌ها را در پوشهٔ محلی `RawAssets/Characters/` بگذارید. این پوشه خارج `Assets/` و ignore شده است.
2. از `tools/phase3/character_pack.example.json` یک کپی با نام `RawAssets/Characters/character_pack.json` بسازید. در template همهٔ شخصیت‌ها `active:false` و حقوق `pending` است؛ بنابراین همان فایل دست‌نخورده یک empty/fallback plan معتبر است، نه pack قابل import.
3. برای هر شخصیت فعال:
   - یک Armature و حداقل یک Skinned Mesh؛
   - ۱۷ استخوان اجباری: `Hips, Spine, Chest, Neck, Head`، دو سری `UpperArm/LowerArm/Hand` و دو سری `UpperLeg/LowerLeg/Foot`؛ Shoulder/Toe/UpperChest اختیاری‌اند؛
   - rest pose واقعاً **T-pose**؛ در Blender محور بالا `+Z` و جلوی شخصیت `-Y` باشد؛ FBX با `Forward=-Z, Up=Y` خروجی شود؛
   - scale اعمال‌شده و uniform، بدون negative scale؛ ارتفاع Ben/DNAlien حدود `1.9 m` و Chromastone حدود `2.25 m`؛
   - وزن هر vertex نرمال، بدون vertex بی‌وزن و حداکثر **۴ influence**؛ degenerate triangle حداکثر ۱٪؛
   - UV برای هر mesh بافت‌دار؛ تمام textureهای external داخل pack و packed textureها سالم؛
   - نام Transform/boneها یکتا؛ budgetهای triangle/bone/material/skinned mesh در manifest.
4. نام‌های رایج `mixamorig:`، `LeftArm/LeftForeArm` و… خودکار شناسایی می‌شوند. در `bone_map` اختیاری، **key نام Unity Humanoid** است (مثل `LeftLowerArm`) و value نام دقیق استخوان در Blender.
5. socket اختیاری با نام `SOCKET_Muzzle`، `SOCKET_Chest`، `SOCKET_Omnitrix` می‌تواند Empty bone-parented باشد. اگر نباشد، از bone و offset/euler متری manifest **در فضای local همان bone** ساخته می‌شود؛ برای orientation دقیق badge، explicit socket توصیه می‌شود. binding نهایی اثر scaleهای `0.01/100` رایج FBX را خنثی می‌کند و توسط coroutine تبدیل `0.08→1` خراب نمی‌شود.
6. انیمیشن‌ها **in-place** باشند؛ locomotion و ability loopها endpoint منطبق داشته باشند. auditor برای هر slice موارد زیر را نمونه‌برداری و validator محدود می‌کند:
   - skeleton + rest/bind transform hash؛
   - loop seam تمام boneها؛
   - حرکت planar/vertical و yaw استخوان Hips؛
   - static بودن gait/actionهایی که باید حرکت داشته باشند.
7. `skeleton_hash` علاوه بر نام/parent، ماتریس rest نسبت به parent و armature را با quantization معادل `0.1 mm` hash می‌کند. این مقدار خطای float32 خروجی FBX را تحمل می‌کند ولی تغییر واقعی bind pose را رد می‌کند. روی skeleton متفاوت، clip را با Humanoid retarget کنید؛ نام bone را جعل نکنید.

## ۴. Audit و ساخت plan

با Blender `4.2+` (تست‌شده روی `4.5.17`):

```powershell
blender -b --python tools/phase3/blender_character_audit.py -- `
  --manifest RawAssets/Characters/character_pack.json --stamp-hashes

python tools/phase3/prepare_characters.py `
  --manifest RawAssets/Characters/character_pack.json
```

- `--stamp-hashes` فقط پس از PASS شدن تمام auditها، hash منابع فعال را اتمیک در manifest می‌نویسد؛ هیچ فیلد licence یا `status` را تغییر نمی‌دهد. بدون این flag می‌توانید hashها را خودتان وارد کنید.
- auditor با `anim_offset=0` فریم‌های واقعی FBX را حفظ می‌کند. اگر `frames`، `take` یا `loop` را در manifest عوض کردید، audit را دوباره اجرا کنید؛ ورودی `clip_audits` قدیمی رد می‌شود.
- `--check` در validator فقط اعتبارسنجی می‌کند و فایل نمی‌نویسد. خواندن manifest/audit با JSON strict انجام می‌شود و `NaN/Infinity` یا canonical output غیرعددی با کد خروج `2` رد می‌شود.
- خروجی‌های عادی:
  - `RawAssets/Characters/import_plan.json`
  - `RawAssets/Characters/ATTRIBUTION.txt`

### Gate کاملاً سینتتیک و بدون دانلود

این آزمون مدل اصلی blocky با UV/skin/rig و ۱۲ نقش animation می‌سازد، hash stamping، loop rejection، rest-transform hash و plan سه شخصیت را بررسی می‌کند:

```bash
blender -b --python tools/phase3/validate_blender_characters.py -- \
  --work-dir /tmp/ben10-phase3-gate --report /tmp/ben10-phase3-gate-report.json
```

فایل‌های تولیدشده را به‌عنوان مدل نهایی منتشر نکنید؛ هدف آن‌ها آزمون contract است. مسیر `--work-dir` باید خالی/جدید باشد.

برای ساخت همان pack آزمایشی در مسیر جداگانهٔ ignoreشده و اجرای تست **imported PlayMode** در Unity (بدون دست زدن به pack واقعی `RawAssets/Characters/`):

```powershell
blender -b --python tools/phase3/generate_synthetic_pack.py -- --output RawAssets/SyntheticQA
blender -b --python tools/phase3/blender_character_audit.py -- `
  --manifest RawAssets/SyntheticQA/character_pack.json --stamp-hashes
python tools/phase3/prepare_characters.py --manifest RawAssets/SyntheticQA/character_pack.json
```

سپس در منوی Import فایل `RawAssets/SyntheticQA/import_plan.json` را انتخاب کنید. پس از پایان QA و پیش از انتشار، `Remove Imported Pack (Use Procedural)` را اجرا کنید تا fixture وارد Build نهایی نشود.

## ۵. Import به Unity

در Editor پس از setup:

```text
Ben10 → Characters (Phase Three) → Import Approved Character Pack...
```

`import_plan.json` را انتخاب کنید. Unity پیش از import و نیز پیش از Build، validator مخزن را دوباره روی `character_pack.json`، منابع و auditهای فعلی اجرا می‌کند و plan/ATTRIBUTION قدیمی یا دست‌کاری‌شده را رد می‌کند؛ بنابراین Python 3 باید در PATH باشد (یا مسیر executable را در environment variable با نام `BEN10_PYTHON` بگذارید). سپس:

```text
Ben10 → Characters (Phase Three) → Validate Current Character Catalog
Ben10 → Characters (Phase Three) → Open Character Animation Lab
```

در Lab دکمهٔ Play را بزنید. حالت `Catalog + Fallback` را با `Force Procedural` مقایسه کنید؛ سرعت m/s، Ground/Jump/Fall/Flight/Death، actionها و markerهای socket را بررسی کنید. Scene آزمایشگاه در `Assets/Generated/` است و وارد Build Settings نمی‌شود.

CLI ویندوز:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.30f1\Editor\Unity.exe" `
  -batchmode -projectPath "$PWD" `
  -executeMethod Ben10.PhaseZero.Editor.PhaseThreeCharacterImporter.ImportFromCommandLine `
  -ben10CharacterPlan "$PWD\RawAssets\Characters\import_plan.json" `
  -logFile "$PWD\Logs\phase3-import.log"
```

Importer هر entry جدید را در staging می‌سازد و دوباره instantiate/validate می‌کند. پیش از حذف نسخهٔ قبلی، Resources قدیمی موقتاً از مسیر Resources خارج می‌شود تا `Resources.Load` دو Catalog نبیند؛ در صورت خطا نسخهٔ قبلی بازیابی می‌شود. اگر یک FBX برای چند ID مشترک باشد، hash، skeleton، bone-map و texture contract هر دو entry باید یکسان باشد. باقی‌ماندن `_staging_` یا `_backup_` پس از crash/خطای cleanup، Import/Build بعدی را fail-closed متوقف می‌کند؛ پس از بررسی، منوی Remove مسیر بازیابی را پاک می‌کند. رد شدن pack توسط validator (exit code `2`) مستقیم و جدا از خطای نبود Python گزارش می‌شود.

### ارتقا یا rollback یک شخصیت

- برای ارتقای فقط یک ID، در manifest فقط همان شخصیت را `active:true` کنید و animation set/avatar rig لازم را نگه دارید. entryهای تأییدشدهٔ دیگر حفظ می‌شوند.
- plan خالی هیچ entryای را حذف نمی‌کند.
- منوهای `Use Procedural for Ben/Chromastone/DNAlien Only` فقط همان ID را از Catalog فعال خارج می‌کنند. Build خودکار این انتخاب را حفظ می‌کند؛ import دستی بعدی که آن ID را داشته باشد دوباره فعالش می‌کند.
- `Remove Imported Pack (Use Procedural)` فقط Generated pack را حذف می‌کند و `RawAssets` را دست نمی‌زند. انتخاب‌های opt-out در `Assets/Generated/Characters/character_import_preferences.json` (محلی و ignoreشده) حفظ می‌شوند؛ حذف آخرین entry یا کل pack باعث import مجدد خودکار در Build بعدی نمی‌شود. Build خودکار prefab شخصیت‌های opt-out را نمی‌سازد؛ فقط اگر rig یک ID مرجع Avatar برای animation library شخصیت فعال باشد، همان rig مرجع بدون prefab آن شخصیت stage می‌شود.
- تعویض catalog در Edit Mode انجام شود؛ instanceهایی که از قبل در Play Mode ساخته شده‌اند تا Play بعدی عوض نمی‌شوند.

## ۶. Build و حجم

`PhaseZeroBuild` پیش از Windows build اگر `RawAssets/Characters/import_plan.json` وجود داشته باشد hash plan را با Catalog می‌سنجد و در صورت تغییر/نقص، import و validate را اجرا می‌کند. بدون plan یا Catalog، procedural fallback حفظ می‌شود. تمام sceneهای فعال Build Settings (از جمله NYC در صورت فعال بودن) با Phase Zero به‌عنوان scene اول ساخته می‌شوند.

- albedo/emission: sRGB، Standalone `BC7`؛
- normal map: linear `BC5`؛
- metallic/occlusion: linear؛
- mipmaps و سقف dimension از manifest؛ texture مشترک با محافظه‌کارانه‌ترین cap فعال؛
- clipهای Humanoid مشترک و `Optimal` compression؛ mesh بدون Read/Write runtime؛
- گزارش `source_bytes` و `import_report.json` فقط مصرف source/import است، **حجم EXE نیست**. حجم رسمی فقط از Unity Build Report و اندازه‌گیری `tools/build_windows.ps1` خوانده می‌شود.

## ۷. چک‌لیست پذیرش روی Unity / GPU

- [ ] Import بدون CS error و بدون Avatar mapping error تمام شد؛ `Validate Current Character Catalog` برابر PASS است.
- [ ] تمام **32 EditMode** و **5 PlayMode** تست اجرا شدند؛ تست imported در حضور Catalog Ignore نشده است (پس از Setup در clean fallback انتظار `4 Passed + 1 Ignored` و با Catalog انتظار `5/5 Passed` است).
- [ ] در Lab هیچ foot sliding شدید، mesh drift جدا از CharacterController، flip محور، T-pose میانی یا loop hitch دیده نمی‌شود.
- [ ] قد Ben/DNAlien و Chromastone و محل پاها متری است؛ markerهای Muzzle/Chest/Omnitrix روی محل درست‌اند.
- [ ] Line، Light، impact VFX، Raycast و damage مربوط به Beam و نیز projectile حملهٔ DNAlien از Muzzle ارزیابی‌شدهٔ همان فریم استفاده می‌کنند؛ پیک Spit/Meleeِ DNAlien با windup `0.45 s` هماهنگ است و ضربهٔ فوری Ben در هر دو backend از impact pose شروع می‌شود.
- [ ] تبدیل Ben↔Chromastone، ScaleIn، badge، Beam/Shield، HUD و health/death در هر backend کار می‌کند.
- [ ] هم Phase Zero و هم NYC sample با pack فعال و با fallback کامل می‌شوند.
- [ ] هیچ shader صورتی یا missing texture وجود ندارد؛ Normal/Metallic/Occlusion از نظر sRGB درست‌اند.
- [ ] Standalone `CHARACTER_ATTRIBUTION.txt` را دارد و notices با pack فعال سازگارند.
- [ ] حجم نهایی زیر 5 GiB و profiling RTX 4060 ثبت شده است.
