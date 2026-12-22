# "Qilinishi kerak bo'lgan ishlar" rejasining holati

**Sana:** 2026-12-21. Belgilar: ✅ bajarildi, 👤 egasining o'zi qiladi, ⏸ ataylab qoldirildi (sababi yozilgan), ❓ qaror kerak.

## 1. Xavfsizlik
- ✅ Joriy maxfiy qiymatlar git'da yo'q (`.env`, user-secrets). `.gitignore` ga `*.dump`, `*.backup`, `*.zip` qo'shildi.
- ✅ Git tarixi tekshirildi: eski `Minio:AccessKey/SecretKey` (lokal MinIO uchun) endi ishlatilmaydi. Docker MinIO boshqa, tasodifiy kalit bilan ishlaydi.
- 👤 Git tarixida eski **lokal PostgreSQL (5432) paroli** bor (`appsettings.Development.json`, origin GitHub'da). Bu baza hozir faqat zaxira; parolini almashtiring yoki bazani o'chiring.
- 👤 `.env` zip bilan tarqalgan bo'lsa: `POSTGRES_PASSWORD`, `MINIO_ROOT_PASSWORD`, `Jwt:SigningKey` ni almashtiring; Telegram tokenini BotFather'da `/revoke`.
- ✅ Arxiv uchun qoida README'da: `git archive -o MedFlow.zip HEAD`.

## 2. Repo va hujjatlar
- ✅ README.md, ARCHITECTURE.md, docs/YANGI_MODUL.md, .editorconfig, commit qoidasi (README).
- ✅ Eskirgan `LOYIHA_ANALIZI.md` o'chirildi (mazmuni ARCHITECTURE.md da yangilangan).

## 3. CI/CD
- ✅ Dockerfile (multi-stage, root emas, `HEALTHCHECK`), `.dockerignore`. Image yig'ilib, ishga tushirib tekshirildi.
- ✅ docker-compose'da `api` xizmati (`--profile api`).
- ✅ `.github/workflows/ci.yml`: build, test (PostgreSQL bilan), zaif paketlar, Docker build, gitleaks.
- 👤 Staging muhit - server tanlanganda.

## 4. Health va monitoring
- ✅ `/health/live`, `/health/ready` (PostgreSQL), javobda ichki ma'lumot yo'q. Docker HEALTHCHECK ulangan.
- ✅ `X-Correlation-ID`, loglarda `CorrelationId` va `UserId`.
- 👤 Zaxirani tiklash sinovi oyiga bir marta (tools/backup/README.md).

## 5. Xavfsizlik va autentifikatsiya
- ✅ Telegram: tekshirildi - bog'lash faqat foydalanuvchining o'z kontakti bilan, tugmalar (bekor qilish, ko'chirish, baho) chat -> telefon -> egasi tekshiruvidan o'tadi. Test qo'shildi.
- ✅ Telegram polling: PostgreSQL qulfi - bir nechta nusxada faqat bittasi `getUpdates` qiladi.
- ✅ MinIO `minioadmin` production'da rad etiladi (kodda bor).
- ✅ Audit logdan `SecurityStamp` ham chiqarildi (test bilan).

## 6. Testlar
- ✅ Auth: noto'g'ri parol, blokirovka, refresh rotatsiyasi, parol almashganda sessiyalar yopilishi, ishdan bo'shatilgan hamshira.
- ✅ Ruxsatlar matritsasi (5 rol x barcha ruxsatlar) va anonim endpointlar ro'yxati.
- ✅ Bron: bir slotga ikki bron (ketma-ket va parallel), o'tgan vaqt.
- ✅ Idempotency, Telegram egalik.
- ✅ Testlar haqiqiy PostgreSQL'da, har safar alohida vaqtinchalik baza.
- ⏸ Testcontainers: hozirgi usul (vaqtinchalik baza + `test` nomi himoyasi) xuddi shu natijani beradi, qo'shimcha paket shart emas.

## 7. Kod tuzilishi
- ✅ `BookingService` (1261 qator), `NurseService`, `SessionService` mavzular bo'yicha `partial` fayllarga bo'lindi (kod o'zgarmagan, solishtirib tekshirildi).
- ✅ 12 ta bo'sh `QueryObjects/` o'chirildi.
- ✅ Build ogohlantirishlari 34 -> 0. Sabab: `Serilog.AspNetCore 11` .NET 8 qo'llamaydigan `Microsoft.Extensions 11` ni olib kirardi - 8.0.3 ga tushirildi.
- ✅ Yangi fayllarda `#nullable enable`.
- ✅ Zaif paketlar: asosiy loyihalarda yo'q edi; test loyihasidagi eski xUnit/Test SDK zaif paketlarni olib kirardi - yangilandi, endi 0.
- ⏸ Interfeyslarni `Concrete/` dan `Interfaces/` ga ko'chirish va `MedFlowServis` nomini o'zgartirish: 100+ faylda namespace o'zgaradi, foydasi faqat ko'rinishda. Joriy tuzilma ARCHITECTURE.md da hujjatlangan.
- ⏸ Domain'da `Nullable` ni butunlay yoqish: yuzlab ogohlantirish, bosqichma-bosqich (yangi fayllardan).

## 8. Biznes ishonchliligi
- ✅ Idempotency-Key: `Bookings/Create`, `Bookings/ReceivePayment`, `Payments/CreateForCourse` (+ frontend kalit yuboradi). Jadval `ADM.IDEMPOTENCY_KEYS`, 24 soatda tozalanadi.
- ✅ Bron to'qnashuvi testlari (`pg_advisory_xact_lock` ishlashi tasdiqlandi).
- ❓ Wallet append-only ledger: ma'lumot modelini o'zgartiradi, eski yozuvlarni ko'chirish kerak - alohida reja va qaror bilan.

## 9. Keyingi bosqichlar
- ❓ Global qidiruv (`pg_trgm`), Soft Delete siyosati (saqlash muddati), Activity Timeline, rol bo'yicha dashboard, backend xabarlari tarjimasi (lotin/kirill) - har biri mahsulot qarori talab qiladi.
- ✅ Excel eksport allaqachon bor (ClosedXML, MIT).

## Texnik ko'rik 2026-12-22, 9-bo'lim: hamshira biriktirish

Qarorlar (egasi bilan kelishilgan): muolaja vaqti o'zgarmaydi (30 daq + uyga 40 daq yo'l); bemor hamshirani o'zi tanlaydi yoki "Istalgan bo'sh hamshira"; so'ralgan jinsdagi hamshira band bo'lsa boshqa jins taklif qilinmaydi, eng yaqin bo'sh vaqtlar ko'rsatiladi.

- ✅ `GET /Nurses/Available` - shu vaqtda bo'sh, mos hamshiralar (o'sha kuni eng kam bandi birinchi) yoki eng yaqin 6 ta bo'sh vaqt (7 kun ichida).
- ✅ Avtomatik biriktirish (`NurseId` berilmasa): parallel so'rovlarda ham bitta hamshira bir vaqtga ikki marta band bo'lmaydi (test).
- ✅ "Qabul qildim": Telegram tugmasi (`bna:{id}`, chat -> telefon -> hamshira tekshiruvi) va hamshira panelidagi tugma (`POST /Bookings/NurseConfirm/{id}`). Xabar faqat biriktirilgan hamshiraga boradi.
- ✅ 10 daqiqa qoidasi: `NurseConfirmSweepService` har daqiqada; bron shu vaqtga mos, bo'sh, o'sha jinsdagi boshqa hamshiraga o'tadi, adminga xabar; eski hamshira qabul qila olmaydi. Hech kim bo'sh bo'lmasa - adminga bir marta ogohlantirish.
- ✅ Bronni faqat biriktirilgan hamshira yakunlaydi (admin ham emas). Admin sabab bilan boshqa hamshiraga o'tkazadi: `POST /Bookings/Reassign/{id}` (audit logga yoziladi).
- ✅ Bitta raqamda bir nechta bemor: `GET /Patients/MyFamily`, `POST /Patients/AddFamilyMember`; bronda `PatientId` - ism va toifa (bola/katta) kartadan, begona karta - 403.
- ⏸ Alohida hamshira boti - hozir kerak emas (egasi qarori). Mini App keyin qilindi (pastda). Hamshira xabarlari mavjud bot orqali boradi.
- ⏸ Bildirishnoma outbox: hozir Telegram xatosi bronni to'xtatmaydi, faqat logga yoziladi.
- Testlar: `NurseAssignmentTests` (13 ta) + haqiqiy API bilan 32 ta tekshiruv (vaqtinchalik baza, 10 daqiqa qoidasi background service orqali).

## Telegram Mini App (2026-12-22)

Bemor va hamshira (admin ham) MedFlow'ni Telegram ichida ochadi, parolsiz kiradi.

- Kirish: `POST /Auth/TelegramLogin { initData }`. Imzo bot tokeni bilan tekshiriladi (`TelegramInitData`, 1 soatdan eski rad etiladi), foydalanuvchi `TELEGRAM_LINKS` (botda ulashgan raqam) orqali topiladi. Bloklangan va faolsizlantirilgan hisob kira olmaydi.
- Bot: `Telegram:MiniAppUrl` (faqat HTTPS) berilsa, chat menyusida "MedFlow" tugmasi, `/start` va raqam ulangandan keyin "MedFlow'ni ochish" tugmasi chiqadi. Berilmasa menyu odatiy holatga qaytadi.
- Frontend: `/tg` sahifasi kiradi va panelga olib boradi; Telegram ichida pastki yozuv yo'q, mavzu Telegram'dan olinadi, sessiya tugasa `/tg` qayta kiritadi. Menyu 360 px telefonga sig'adi.
- Sinov tunneli: `tools/miniapp-tunnel.ps1` (cloudflared). Boshqa manzildan ochilganda frontend API'ga Vite proksisi (`/backend`) orqali boradi.
- Testlar: `TelegramMiniAppTests` (3 ta), API E2E 13/13, brauzerda 360/375/390/412/1280 px.
- Qilinmagan: doimiy server/domen (hozir faqat tunnel bilan sinov).
