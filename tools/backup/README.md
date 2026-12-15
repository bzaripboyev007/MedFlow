# MedFlow: ma'lumotlar bazasi zaxirasi

## 1. Parolni xavfsiz sozlash (bir marta)
`%APPDATA%\postgresql\pgpass.conf` faylini yarating (papka bo'lmasa, yarating) va bitta qator yozing:

    localhost:5432:medflow_dev:medflow:PAROL

(ishlab chiqarishda baza nomi `medflow`). Parol skriptda ham, logda ham ko'rinmaydi.

## 2. Qo'lda sinab ko'rish
    powershell -ExecutionPolicy Bypass -File D:\MedFlow\tools\backup\backup-db.ps1

Natija: `D:\MedFlowBackups\medflow_dev_YYYYMMDD_HHMMSS.dump` va `backup.log`.

## 3. Har kuni avtomatik (Windows Task Scheduler)
Administrator PowerShell'da (har kuni soat 03:00):

    schtasks /Create /TN "MedFlow DB backup" /SC DAILY /ST 03:00 /RU SYSTEM `
      /TR "powershell -NoProfile -ExecutionPolicy Bypass -File D:\MedFlow\tools\backup\backup-db.ps1"

Eslatma: `SYSTEM` hisobida `%APPDATA%` boshqa joyda bo'ladi, shuning uchun parolni `PGPASSWORD`
tizim muhit o'zgaruvchisiga yozing yoki `/RU` o'rniga o'z Windows foydalanuvchingizni bering.

## 4. Tiklash
    pg_restore -h localhost -U medflow -d medflow_tiklangan --no-owner --clean --if-exists FAYL.dump

Avval bo'sh baza yarating. **Zaxira kamida oyiga bir marta alohida bazada tiklab ko'rilishi kerak** —
tiklab ko'rilmagan zaxira ishonchli emas. Nusxalarni boshqa diskka/kompyuterga ham ko'chirib turing.
