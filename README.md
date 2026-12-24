# MedFlow API

Uyda va klinikada hamshiralik xizmati: bron, davolash kurslari, seanslar, dorixona, to'lovlar, hisobotlar.
Bu repo - backend (ASP.NET Core Web API). Frontend (React + Vite) alohida repoda: `MedFlow-Repo`.

| | |
|---|---|
| Platforma | .NET 8, ASP.NET Core, EF Core 8 (Npgsql) |
| Baza | PostgreSQL 17 |
| Fayllar (retseptlar) | MinIO (S3), yopiq bucket `medflow-prescriptions` |
| Xabarlar | Telegram bot (OTP, eslatmalar) |
| Loglar | Serilog, konsol |
| Testlar | xUnit, haqiqiy PostgreSQL |

Arxitektura: [ARCHITECTURE.md](ARCHITECTURE.md). Yangi modul qo'shish: [docs/YANGI_MODUL.md](docs/YANGI_MODUL.md).
Dori savol-javobi (sinov, o'chiq): [docs/DORI_SAVOL_JAVOB.md](docs/DORI_SAVOL_JAVOB.md).

## Ishga tushirish (dev)

Kerak: .NET 8 SDK (yoki yangirog'i), Docker Desktop.

```bash
# 1. PostgreSQL + MinIO
cp .env.example .env          # parollarni o'zgartiring
docker compose up -d

# 2. Maxfiy sozlamalar - faylga emas, user-secrets'ga (MedFlow papkasida)
cd MedFlow
dotnet user-secrets set "ConnectionStrings:Default" "Host=127.0.0.1;Port=5433;Database=medflow_dev;Username=medflow;Password=<POSTGRES_PASSWORD>"
dotnet user-secrets set "Minio:AccessKey" "medflow"
dotnet user-secrets set "Minio:SecretKey" "<MINIO_ROOT_PASSWORD>"
dotnet user-secrets set "Jwt:SigningKey" "<kamida 32 belgili tasodifiy satr>"
dotnet user-secrets set "Telegram:BotToken" "<ixtiyoriy>"
cd ..

# 3. Baza sxemasi
dotnet ef database update --project MedFlow.DataLayer.Repository --startup-project MedFlow

# 4. API: http://localhost:5000, Swagger: http://localhost:5000/swagger
dotnet run --project MedFlow
```

Visual Studio'da: `MedFlow` loyihasini Startup qilib, F5.

MinIO konsoli: http://localhost:9001 (login `.env` dagi `MINIO_ROOT_USER` / `MINIO_ROOT_PASSWORD`).
Batafsil: [tools/docker/README.md](tools/docker/README.md). Zaxira: [tools/backup/README.md](tools/backup/README.md).

### API konteynerda (ixtiyoriy)

```bash
# .env ga JWT_SIGNING_KEY yozing, keyin:
docker compose --profile api up -d --build     # http://localhost:5080
```

Konteyner `Production` muhitida ishlaydi va migratsiyalarni o'zi qo'llamaydi (3-qadam avval bajarilgan bo'lishi kerak).
Bitta Telegram bot tokeni bilan faqat bitta backend ishlay oladi - VS'dagi backend ham ishlayotgan bo'lsa,
`TELEGRAM_BOT_TOKEN` ni bo'sh qoldiring.

## Health

| Endpoint | Nima tekshiradi |
|---|---|
| `GET /health/live` | Jarayon tirik (Docker HEALTHCHECK) |
| `GET /health/ready` | PostgreSQL ulanishi; ulanmasa 503 |
| `GET /api/health` | Eski endpoint, frontend ishlatadi |

Har javobda `X-Correlation-ID` sarlavhasi bor. Foydalanuvchi xato haqida xabar bersa, shu ID loglarda qidiriladi.

## Testlar

Testlar haqiqiy PostgreSQL'da ishlaydi: har ishga tushishda vaqtinchalik `medflow_test_xxxx` bazasi ochiladi,
migratsiyalar qo'llanadi, oxirida baza o'chiriladi. Ulanish:

1. `MEDFLOW_TEST_CONNECTION` muhit o'zgaruvchisi, yoki
2. `MedFlow` user-secrets'idagi `ConnectionStrings:Default` (faqat baza nomi almashtiriladi).

```bash
dotnet test MedFlow.Tests -c Release
```

Foydalanuvchida `CREATEDB` huquqi bo'lmasa, oldindan ochilgan `medflow_test` bazasi tozalanib ishlatiladi
(nomida `test` bo'lmagan bazaga ulanish rad etiladi).

## Migratsiyalar

```bash
dotnet ef migrations add <Nomi> --project MedFlow.DataLayer.Repository --startup-project MedFlow
dotnet ef database update      --project MedFlow.DataLayer.Repository --startup-project MedFlow
```

Yangi migratsiyani commit qilishdan oldin ko'rib chiqing: katta jadvalni qulflaydigan amal (ustun turini
o'zgartirish, `NOT NULL` ni standart qiymatsiz qo'shish), qaytarib bo'lmaydigan o'chirish, `Down()` ishlashi.

## CI

`.github/workflows/ci.yml`: restore, Release build, testlar (PostgreSQL service bilan), zaif paketlar tekshiruvi,
Docker image build, gitleaks (maxfiy kalitlar qidiruvi).

## Maxfiy ma'lumotlar

- `.env`, user-secrets, `appsettings.*.json` dagi parollar git'ga tushmaydi. `.env` - faqat `.env.example` dan nusxa.
- Repo'ni zip qilib yuborishda `.env`, `.vs/`, `bin/`, `obj/`, `.claude/` ni qo'shmang. Eng oson yo'li:
  `git archive -o MedFlow.zip HEAD` - faqat git'dagi fayllar kiradi.
- Kalit tasodifan oshkor bo'lsa, uni almashtiring (rotate). Tarixdan o'chirish yetarli emas.

## Commit xabarlari

Qisqa va tavsifli, [Conventional Commits](https://www.conventionalcommits.org/) uslubida:

```
feat(booking): bronni kursga aylantirish
fix(stock): kurs dorisi summasi ikki marta hisoblanardi
docs: README ga ishga tushirish qadamlari
test(auth): refresh token rotatsiyasi
refactor(nurse): ...   chore(ci): ...
```

`B`, `aa`, `new`, `add` kabi xabarlar tarixda nima o'zgarganini topishni imkonsiz qiladi.
