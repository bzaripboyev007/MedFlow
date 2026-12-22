# Dev muhit (Docker)

1. Docker Desktop o'rnating va ishga tushiring.
2. `D:\MedFlow` papkasida: `copy .env.example .env`, so'ng `.env` ichidagi parollarni o'zgartiring.
3. `docker compose up -d`  - PostgreSQL (port **5433**) va MinIO (9000, konsol 9001) ko'tariladi.
4. Backend ulanishi (parolni user-secrets'ga yozing, faylga emas):

       cd MedFlow
       dotnet user-secrets set "ConnectionStrings:Default" "Host=127.0.0.1;Port=5433;Database=medflow_dev;Username=medflow;Password=PAROL"
       dotnet user-secrets set "Minio:AccessKey" "medflow"
       dotnet user-secrets set "Minio:SecretKey" "MINIO_PAROLI"

5. Bazani yarating: `dotnet ef database update --project MedFlow.DataLayer.Repository --startup-project MedFlow`
6. Testlar: `MEDFLOW_TEST_CONNECTION` ni shu bazaga yo'naltiring (medflow_test bazasi avtomatik ochiladi),
   keyin `dotnet test MedFlow.Tests`.
7. Retseptlar uchun yopiq bucket (`medflow-prescriptions`) `minio-init` xizmati tomonidan avtomatik yaratiladi.
   Boshqa nom kerak bo'lsa: `.env` da `MINIO_BUCKET` va user-secrets'da `Minio:BucketName` ni bir xil qiling.

To'xtatish: `docker compose down`. Ma'lumotlar bilan birga o'chirish: `docker compose down -v`.
Zaxira: tools/backup (MEDFLOW_DB_PORT=5433 bilan).
