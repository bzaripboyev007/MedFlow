# Dori yo'riqnomasi bo'yicha savol-javob (RAG namunasi)

**Holati:** sinov va o'rganish uchun, standart holatda o'chiq (`MedicineQa:Enabled = false`). Bazaga tegmaydi, migratsiya va yangi
NuGet paket yo'q. Klinikada ishlatishdan oldin pastdagi "Klinikaga chiqarishdan oldin" bo'limini bajaring.

`POST /MedicineQa/Ask` - ombordagi dori tanlanadi, savol o'zbekcha beriladi, javob faqat shu dorining yo'riqnomasidan olinadi va
yonida asl jumla, bo'lim nomi va havola turadi. Ruxsat: `Medicine.View` (hamshira, dorixonachi, admin).

## Qanday ishlaydi

```
savol + MedicineId
  1. LeafletMatcher   ta'sir etuvchi modda -> yo'riqnoma. Boshqa doza, boshqa shakl yoki aralash dori bo'lsa rad etadi
  2. LeafletSearch    savolga eng yaqin 5 ta bo'lak (kalit so'z + embedding)                         <- Retrieval
  3. LeafletAnswerer  bo'laklar + savol promptga qo'yiladi                                           <- Augmented
  4. IAiModel         model JSON qaytaradi: javob va iqtiboslar                                      <- Generation
  5. AnswerGuard      iqtibos yo'riqnomada aynan bormi, javobdagi raqam iqtibosda bormi? Yo'q bo'lsa: "topa olmadim"
```

| Tushuncha | Kodda |
|---|---|
| **Chunking** - matnni bo'laklash | `LeafletSearch.Split`: bo'lim = bo'lak, 900 belgidan uzuni qator chegarasida bo'linadi |
| **Embedding** - matn ma'nosining vektori; yaqin ma'no = yaqin vektor | `IAiModel.EmbedAsync`, `LeafletSearch.Cosine` |
| **Hybrid search** - so'z va ma'no bo'yicha qidiruvni birlashtirish | `LeafletSearch.FindAsync` (RRF) |
| **Grounding** - javobni manbaga bog'lash | `LeafletAnswerer.SystemPrompt` + `AnswerGuard` |
| **Evals** - kutilgan javobli savollar | `tools/MedicineQa.Eval/questions.json` |

Kodni shu tartibda o'qing: `questions.json` -> `LeafletAnswerer` -> `LeafletSearch` -> `AnswerGuard`.

## Ishga tushirish

**AI'siz** (kalit ham, model ham kerak emas): yo'riqnomaning mos bo'limlarini ko'rsatadi.

```bash
cd MedFlow
dotnet user-secrets set "MedicineQa:Enabled" "true"
dotnet run
```

Omborda nomi `Ibuprofen 200 mg`, faol moddasi `ibuprofen` bo'lgan dori oching, keyin Swagger'da `POST /MedicineQa/Ask`:

```json
{ "medicineId": 1, "question": "Yurak operatsiyasidan oldin berish mumkinmi?" }
```

**AI bilan, o'z kompyuteringizda** ([Ollama](https://ollama.com), bepul, savol kompyuterdan chiqmaydi):

```bash
ollama pull bge-m3
ollama pull gemma3:4b

cd MedFlow
dotnet user-secrets set "MedicineQa:BaseUrl" "http://localhost:11434/v1"
dotnet user-secrets set "MedicineQa:EmbeddingModel" "bge-m3"
dotnet user-secrets set "MedicineQa:ChatModel" "gemma3:4b"
```

Model tanlash: o'zbekcha (lotin) grammatika testida Gemma 3 12B - 92,9%, Gemma 3 4B - 86,9%, Qwen3.5-9B - 80,0%
([UzBLiMP](https://arxiv.org/pdf/2612.01807), 18-jadval). Bu til bo'yicha ball, tibbiy aniqlik emas - uni pastdagi evals o'lchaydi.

**Boshqa provayder:** OpenAI formatini qo'llasa, faqat `BaseUrl`, model nomlari va `MedicineQa:ApiKey` (user-secrets) almashadi.
Qo'llamasa, `IAiModel` ning yangi klassi yoziladi va `Infrastructure/DependencyInjection.cs` da almashtiriladi. Tashqi provayderda
savol matni unga yuboriladi va pul sarflanadi.

## Evals

```bash
dotnet run --project tools/MedicineQa.Eval
dotnet run --project tools/MedicineQa.Eval -- --MedicineQa:ChatModel=gemma3:12b --MedicineQa:PassageCount=8
```

Xuddi shu user-secrets'ni o'qiydi. Qidiruv 90% dan, javob 80% dan past bo'lsa yoki javobi yo'q savolga javob berib yuborsa, 1 kodi bilan tugaydi.
49 ta savol: 40 tasining javobi bor, 9 tasiniki yo'q ("topa olmadim" deyilishi kerak). Bo'linishi: `dev` - sozlashda ishlatiladi,
`holdout` - faqat yakuniy o'lchov, `casual` - lug'atdan keyin qo'shilgan so'zlashuv uslubidagi savollar.

**2026-12-24 natijasi, modelsiz (faqat kalit so'z), birinchi 5 bo'lakda to'g'ri bo'lim bormi:**

| dev | holdout | casual | jami |
|---|---|---|---|
| 21/21 | 7/7 | **3/12** | 31/40 |

100% ga aldanmang: `dev` va `holdout` savollarini ham, lug'atni ham bitta muallif yozgan. Haqiqiy manzara - `casual`: "davleniyasi bor",
"izjoga", "axlati qorayib ketdi" kabi so'zlar lug'atda yo'q. Embedding aynan shu bo'shliq uchun kerak.
Birinchi bo'lakning o'zi to'g'ri chiqishi 24/40: yo'riqnomada atigi 13-16 bo'lim bor, 5 tasini olganda tasodifan ham topiladi, shuning uchun
ikkala qatorga ham qarang.
**Embedding va javob modeli bilan natija hali o'lchanmagan** (yozilgan muhitda model yo'q edi). Birinchi ishingiz - shu jadvalni to'ldirish.

Sinab ko'rish uchun: 1) `EmbeddingModel` ni yoqib `casual` ni solishtiring; 2) `PassageCount=20` bilan butun yo'riqnomani bering:
qisqa hujjatda bu RAG'dan yaxshiroq chiqishi mumkin; 3) `AnswerGuard` rad etgan javoblarni o'qing.

## Yo'riqnomalar

`MedFlow.Infrastructure/MedicineQa/Leaflets/*.json`: ibuprofen 200 mg, paratsetamol 500 mg, loratadin 10 mg, omeprazol 20 mg (tabletka).
Matn AQSh Milliy tibbiyot kutubxonasining [DailyMed](https://dailymed.nlm.nih.gov/) saytidan inglizcha asl holida olingan (aloqa ma'lumotlari va
qadoq yozuvlari tashlab ketilgan, ayrim bo'lim nomlari bir xillashtirilgan). Shu yorliqlarni FDA openFDA orqali ham beradi,
[litsenziyasi](https://open.fda.gov/license) CC0: boshqacha ko'rsatilmagan bo'lsa, erkin ishlatish mumkin.

Yangi dori qo'shish: shu formatda JSON fayl, keyin `questions.json` ga unga oid savollar.

## Cheklovlar

- `AnswerGuard` iqtibos va raqamni tekshiradi, tarjima ma'nosini emas: "mumkin emas" o'rniga "mumkin" yozilsa sezmaydi. Shuning uchun asl jumla doim ko'rinadi.
- Ism yozilgan savolni kod ushlab qola olmaydi, faqat uzun raqamlarni (telefon, pasport) rad etadi.
- Yo'riqnomalar AQSh preparatlariniki. O'zbekistondagi preparatniki boshqacha bo'lishi mumkin.

## Klinikaga chiqarishdan oldin

1. Yo'riqnomalarni ombordagi aynan shu preparatnikiga almashtirish (ishlab chiqaruvchi matnini ishlatish huquqi bilan).
2. Farmatsevt `questions.json` dagi kutilgan javoblarni tekshirib, o'z savollarini qo'shishi.
3. Tanlangan model bilan evals: javobi yo'q savollarga 0 ta noto'g'ri javob.
4. Yo'riqnomalar ko'paysa, ularni bazaga va `pgvector` ga o'tkazish (`ILeafletSource`, `LeafletSearch`).
