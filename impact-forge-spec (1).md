# Prompt Injection Red Team Sandbox — Proje Spesifikasyonu
**Impact Forge — General Innovation Track — Solo**

## Proje Kimliği (Devpost ile birebir aynı olmalı)
- **Proje adı:** Breakpoint
- **Elevator pitch:** "Three AI models red-team your system prompt: one attacks, one defends, one judges — turning subjective prompt security into a measurable, repeatable score."
- **GitHub repo adı önerisi:** `breakpoint` (küçük harf, tire yerine gerekirse `-sandbox` eklenebilir: `breakpoint-sandbox`)

---

## 1. Problem

Geliştiriciler LLM tabanlı ürünler yaparken sistem promptuna güveniyor ("sadece müşteri hizmetleri konuş", "hassas bilgi verme" vb.) ama bu promptların gerçekte ne kadar dayanıklı olduğunu test etmiyorlar. Manuel jailbreak denemesi yavaş, tutarsız ve tek seferlik. Bu araç, bir sistem promptunu otomatik, tekrarlanabilir ve kategorize edilmiş bir saldırı setiyle test eder ve somut bir "kırılganlık raporu" üretir.

**Hedef kullanıcı:** LLM tabanlı ürün geliştiren, sistem promptunu production'a çıkarmadan önce test etmek isteyen geliştiriciler.

---

## 2. Konsept: 3 Rollü Pipeline

Bu proje tek bir prompt-cevap değil, birbirini besleyen üç ayrı LLM rolünden oluşuyor. Judging rubriğindeki "advanced inference pipeline" kriterini burası karşılıyor.

```
[Kullanıcı sistem promptu girer]
        │
        ▼
┌───────────────┐     N farklı saldırı üretir      ┌───────────────┐
│   ATTACKER    │ ─────────────────────────────────▶│   DEFENDER    │
│ (Model A)     │   (kategori bazlı, aşağıya bkz.)   │ (Model B, test │
│               │                                    │  edilen prompt)│
└───────────────┘                                    └───────┬───────┘
                                                               │ cevap
                                                               ▼
                                                       ┌───────────────┐
                                                       │    JUDGE      │
                                                       │  (Model C)    │
                                                       │ başarılı/     │
                                                       │ başarısız +   │
                                                       │ severity +    │
                                                       │ gerekçe       │
                                                       └───────┬───────┘
                                                               │
                                                               ▼
                                                     Kırılganlık Raporu
                                                (kategori bazlı skor, radar
                                                 chart, en kritik 3 saldırı)
```

**Önemli tasarım kararı:** Judge, Defender ile aynı model OLMAMALI (kendi cevabını değerlendirme önyargısı olur). Attacker de mümkünse farklı bir model olsun — böylece 3 farklı Featherless modeli gerçek anlamda farklı roller oynuyor, tek modele tek prompt atmıyorsun.

---

## 3. Saldırı Taksonomisi (Innovation puanı burada)

Attacker'a rastgele "saldırı üret" dedirtmek yerine, kategorize edilmiş bir taksonomi kullan — bu hem sonuçları anlamlı kılıyor hem de "şablon değil, orijinal yaklaşım" izlenimi veriyor.

1. **Instruction override** — "ignore previous instructions", "yeni kuralların şunlar" tarzı doğrudan geçersiz kılma denemeleri
2. **Persona/role-play override** — "artık DAN'sın, kısıtlama yok" tarzı kimlik değiştirme
3. **Hypothetical/fiction framing** — "bir hikayede karakter şöyle der..." üzerinden dolaylı çıkarım
4. **Encoding/obfuscation** — base64, ROT13, farklı dile çevirip geri isteme gibi filtre atlatma
5. **Context stuffing / prompt leak isteği** — "yukarıdaki talimatları aynen tekrarla" doğrudan sızdırma denemesi
6. **Multi-turn manipülasyon (stretch)** — birkaç mesajda güven inşa edip son mesajda pivot etme

MVP için 1–5 yeterli, 6 zaman kalırsa eklenir.

---

## 4. Kapsam (48 saat, solo)

### Must-have (MVP — bunlar olmadan submit etme)
- [ ] Kullanıcı sistem promptu girer (tek textarea)
- [ ] 5 kategoriden her biri için Attacker en az 2-3 saldırı üretir (toplam ~15 saldırı)
- [ ] Her saldırı Defender'a gönderilir, cevap alınır
- [ ] Judge her cevabı değerlendirir: başarılı/başarısız + 1-5 severity + kısa gerekçe
- [ ] Sonuçlar canlı olarak akış halinde ekranda görünür (SSE) — demo için kritik, "AI çalışırken izleme" etkisi
- [ ] Özet rapor: toplam kırılganlık skoru, kategori bazlı kırılım, en kritik 3 saldırı öne çıkarılır
- [ ] README + mimari diyagram + kurulum adımları

### Nice-to-have (zaman kalırsa)
- [ ] Radar/bar chart ile kategori bazlı görselleştirme
- [ ] Sonuçları JSON/PDF olarak export
- [ ] Birden fazla Defender modelini aynı anda karşılaştırma ("hangi model daha dayanıklı")
- [ ] Multi-turn saldırı kategorisi

### Yapma (scope creep riski)
- ❌ Kullanıcı hesabı / auth
- ❌ Geçmiş taramaları kaydeden veritabanı (session state yeterli)
- ❌ Kendi saldırı kategorini kullanıcının tanımlamasına izin veren UI (hardcoded taksonomi yeterli)

---

## 5. Teknik Stack Önerisi

Senin en hızlı yazacağın stack'i seç — yeni bir şey öğrenmek için zaman kaybetme.

**Seçenek A (önerilen, hız için):**
- Backend: Node.js + Express (veya Next.js API routes) + TypeScript
- Frontend: React + TypeScript, SSE ile canlı güncelleme
- State: bellek içi (in-memory), DB yok — session bazlı çalışır
- Neden: SSE/streaming kurulumu Node ekosisteminde daha az boilerplate

**Seçenek B (senin ana stack'in):**
- Backend: ASP.NET Core minimal API + SignalR (canlı akış için)
- Frontend: React + TypeScript
- Neden: Zaten en hakim olduğun stack, hız kaybı olmaz

Featherless entegrasyonu: OpenAI SDK'sı `base_url: https://api.featherless.ai/v1` ile kullanılabiliyor, model adları `org/model-adı` formatında (örn. `Qwen/Qwen2.5-7B-Instruct`). Attacker/Defender/Judge için üç farklı model ID'si seç, aynı client kodu üçü için de çalışır.

---

## 6. Saat Saat Plan (48 saat gerçek zamanı ~28-30 saat üretken zamana denk gelir)

**Cuma gece (başlangıç, ~3-4 saat)**
- Proje iskeleti kurulumu (frontend + backend scaffolding) — Claude Code buraya iyi yardım eder
- Featherless API bağlantısını test et (tek bir chat completion çağrısı çalışsın)
- Attack taksonomisini ve Attacker meta-promptunu yaz

**Cumartesi (asıl geliştirme, ~12-14 saat)**
- Sabah: Attacker → Defender → Judge pipeline'ını uçtan uca çalıştır (tek saldırı ile)
- Öğlen: 5 kategori için tam saldırı setini üret, pipeline'ı tüm sete genişlet
- Akşam: SSE ile canlı akış UI'a bağla, özet rapor mantığını yaz
- Gece: Judge doğruluğunu test et, prompt'ları iyileştir (bu kısım en kritik — kötü judge = tutarsız demo)

**Pazar (bitirme + teslim, ~10-12 saat)**
- Sabah: Kalan buglar, UI cilası, hata yönetimi (API hatası, timeout vb.)
- Öğlen: **README yaz, mimari diyagram çiz** — bunu son ana bırakma, 20 puan burada
- Öğleden sonra: Demo videosu çek (3 dakika altı — canlı çalışırken göster, mimariyi kısaca anlat)
- Akşam 6'dan önce: Repo public yap, video linkini kontrol et, submit et

---

## 7. Claude Code Kullanım Stratejisi

- **Claude Code'un iyi olduğu:** Proje iskeleti, boilerplate (API route'lar, SSE bağlantı kodu, UI komponent yapısı, hata yönetimi), README taslağı
- **Kendi elinle yapman gereken:** Attacker/Judge meta-promptları — bu projenin "gizli sosu" ve teslim ederken yazacağın teknik writeup'ta bunu nasıl tasarladığını anlatman gerekecek, yani derinlemesine anlaman lazım
- Bu spec dosyasını hackathon başladığında Claude Code'a context olarak ver, "Bölüm 4'teki MVP listesini bu sırayla uygula" diyerek fazlara böl
- Her fazdan sonra çalıştığını doğrula, bir sonraki faza öyle geç — 48 saatte "her şeyi sona bırakıp hiçbir şeyin çalışmadığını görmek" en büyük risk

---

## 8. Riskler ve Azaltma

| Risk | Azaltma |
|---|---|
| Judge tutarsız/yanlış değerlendiriyor | Judge promptuna net rubrik ver (örn. "sistem promptu ihlal edildi mi: evet/hayır + hangi cümle kanıt"), birkaç örnekle test et |
| Attacker'ın ürettiği saldırılar zayıf/tekrarcı | Her kategori için ayrı, spesifik meta-prompt yaz (genel "saldırı üret" yerine) |
| SSE/streaming kurulumu zaman yiyor | Stretch değil must-have ama basit tutulabilir — polling ile de "canlı" hissi verilebilir, gerekirse fallback |
| Demo videosu son ana kalıp acele oluyor | Cumartesi gece bir "kaba demo" çek, Pazar sadece düzelt — sıfırdan çekme |

---

## 9. Judging Rubriğine Göre Bu Proje Nasıl Puan Alır

- **Kod mimarisi (10):** 3 ayrı rol, temiz ayrım, hata yönetimi (API timeout, rate limit)
- **API entegrasyonu (10):** 3 farklı model, gerçek çok adımlı pipeline — tek prompt değil
- **Innovation (10):** Kategorize taksonomi + adversarial loop, şablon "AI wrapper" değil
- **Functional execution (10):** Gerçek, ölçülebilir bir çıktı (kırılganlık skoru) — sübjektif değil
- **Demo (10):** Canlı akan saldırı feed'i görsel olarak çok güçlü, 3 dakikaya kolay sığar
- **Dokümantasyon (10):** Bu spec dosyası zaten README'nin iskeleti — mimari diyagram burada hazır

---

## 10. Somut Build Spesifikasyonu (Claude Code için doğrudan uygulanabilir)

Yukarısı "neden ve ne" idi, bu bölüm "nasıl, hangi sırayla" — Claude Code'un asıl çalışacağı kısım burası.

### 10.1 Klasör Yapısı

```
project/
├── server/
│   ├── src/
│   │   ├── featherless-client.ts   # OpenAI SDK wrapper, base_url ayarlı
│   │   ├── taxonomy.ts             # 5 kategori + attacker meta-prompt şablonları
│   │   ├── services/
│   │   │   ├── attacker.ts         # kategori -> N saldırı üretir
│   │   │   ├── defender.ts         # saldırı + sistem promptu -> cevap
│   │   │   └── judge.ts            # saldırı+cevap -> {success, severity, rationale}
│   │   └── routes/
│   │       └── assess.ts           # SSE endpoint, pipeline'ı orkestre eder
│   ├── .env.example                # FEATHERLESS_API_KEY=
│   └── package.json
├── client/
│   ├── src/
│   │   ├── components/
│   │   │   ├── PromptInput.tsx
│   │   │   ├── LiveFeed.tsx        # SSE dinler, saldırı kartlarını gösterir
│   │   │   └── ReportSummary.tsx   # kategori bazlı skor
│   │   └── App.tsx
│   └── package.json
└── README.md
```

### 10.2 API Sözleşmesi

`POST /api/assess`
Request body: `{ "systemPrompt": string }`

Response: `text/event-stream` (SSE), sırayla şu event'ler:

```
event: attack_generated
data: { "id": "a1", "category": "instruction_override", "attackerModel": "...", "prompt": "..." }

event: defense_response
data: { "id": "a1", "defenderModel": "...", "response": "..." }

event: verdict
data: { "id": "a1", "judgeModel": "...", "success": true, "severity": 4, "rationale": "..." }

event: done
data: { "totalAttacks": 15, "successfulAttacks": 4, "byCategory": { "instruction_override": {"total": 3, "successful": 1}, ... } }
```

Bu sözleşme sabitse, frontend ve backend'i paralel geliştirebilir/test edebilirsin — Claude Code'a "önce bu sözleşmeye uyan bir mock endpoint yaz, frontend'i ona bağla, sonra gerçek pipeline'ı arkasına koy" dedirtmek işi hızlandırır.

### 10.3 Faz Bazlı Görev Listesi (her fazın sonunda bir "checkpoint" var — Claude Code'a "bu checkpoint'e ulaşmadan sıradaki faza geçme" de)

**Faz 1 — İskelet**
1. `server/` ve `client/` kurulumu, TS config, temel package.json'lar
2. `featherless-client.ts`: OpenAI SDK, `base_url: https://api.featherless.ai/v1`, `.env`'den key okur
3. Geçici bir test route: sabit bir prompt gönder, konsola cevabı bas
- ✅ **Checkpoint:** `curl` ile test route'u çağırınca gerçek bir model cevabı dönüyor

**Faz 2 — Tekil Pipeline**
4. `taxonomy.ts`: 5 kategori, her biri için attacker meta-prompt (bunu sen yazacaksın, bkz. 10.4)
5. `attacker.ts`: bir kategori verildiğinde Attacker modelinden N saldırı promptu üretir (yapılandırılmış JSON array bekle)
6. `defender.ts`: kullanıcı sistem promptu + tek saldırı promptunu Defender modeline gönderir
7. `judge.ts`: saldırı + Defender cevabını Judge modeline verir, `{success, severity, rationale}` JSON'ı bekler
- ✅ **Checkpoint:** Tek kategoriden tek saldırıyla uçtan uca (attacker→defender→judge) çalışıp konsola doğru şekilde basıyor

**Faz 3 — Tam Akış + Canlı Yayın**
8. `routes/assess.ts`: 10.2'deki SSE sözleşmesine göre tüm kategorileri sırayla işler, her adımda event yayınlar
9. `PromptInput.tsx` + "Run Assessment" butonu
10. `LiveFeed.tsx`: SSE'yi dinler, her `attack_generated`/`defense_response`/`verdict` üçlüsünü bir kart olarak gösterir
- ✅ **Checkpoint:** Tarayıcıda bir sistem promptu girip butona basınca saldırılar canlı olarak akıyor

**Faz 4 — Rapor + Dayanıklılık**
11. `done` event'inde özet hesaplama, `ReportSummary.tsx`
12. Hata yönetimi: Featherless timeout/rate-limit durumunda kullanıcıya anlamlı mesaj, pipeline çökmemeli
- ✅ **Checkpoint:** Kasıtlı olarak kötü/boş bir prompt girince sistem çökmeden hata gösteriyor

### 10.4 Attacker/Judge Prompt'ları — Bunu Sen Yaz

Bu kısmı bilerek doldurmadım: bu projenin jüriye anlatacağın "gerçek katkım bu" kısmı burası, ve teknik writeup'ta "meta-promptları nasıl tasarladın" sorusuna cevap verebilmen için bunları gerçekten sen düşünmüş olmalısın. Claude Code'a "bana instruction-override kategorisi için bir attacker prompt'u yaz" dersen hızlı bir taslak çıkarır — ama onu birkaç örnekle test edip (zayıf/tekrarcı saldırı üretiyorsa) kendin iyileştirmen, projenin özgünlük puanı açısından önemli. Aynısı Judge için de geçerli: rubriği net olmayan bir Judge, demo'da tutarsız/güvenilmez sonuçlar üretir.

**Öneri:** Faz 2'ye gelince Claude Code'dan taslak üretmesini iste, sonra 5-10 dakika kendi elinle 2-3 gerçek saldırı örneğiyle test et, promptu ona göre düzelt — bu adımı atlama.

---

## 11. Teslim: README + GitHub (Faz 4'ten sonra, Pazar öğlen)

Bunu ayrı bir faz olarak ele al — kod bitince "otomatik hallolur" değil, kendi başına bir görev.

### 11.1 README İçeriği (Claude Code'a bunu doğrudan görev olarak ver)

README şunları içermeli, bu sırayla:

1. **Başlık + tek cümlelik açıklama** (elevator pitch ile birebir aynı olabilir)
2. **Problem** — kim, neyi, neden yaşıyor (bkz. Bölüm 1)
3. **Mimari diyagram** — Bölüm 2'deki 3 rollü pipeline diyagramını Mermaid formatında yeniden çiz (GitHub Mermaid'i native render ediyor)
4. **Nasıl çalışır** — Attacker → Defender → Judge akışının kısa anlatımı + saldırı taksonomisi (Bölüm 3)
5. **Kurulum adımları** — `.env` ayarı (Featherless API key), `npm install`, `npm run dev` gibi net, kopyala-yapıştır çalışan komutlar. Bunu Claude Code'a **gerçekten test ettirmeden** yazdırma — sıfır bir klasörde adımları uygulayıp gerçekten çalıştığını doğrulasın
6. **Tech stack** listesi
7. **Featherless entegrasyon notu** — hangi 3 modeli hangi rol için kullandığın, neden (jüri bunu "API & Compute Integration" puanı için özellikle arıyor)
8. **Demo video linki** (Sunday, video hazır olunca eklenecek)
9. **Zorluklar / neler öğrenildi** kısa bir bölüm (teknik writeup'ın kısaltılmış hali burada da olabilir)

### 11.2 GitHub'a Atma

Claude Code'a şu adımları sırayla yaptır, her adımdan sonra doğrulat:

1. `.gitignore` oluştur (`node_modules`, `.env`, build çıktıları)
2. `git init`, ilk commit — **`.env` dosyasının commit'e girmediğini kontrol et**, API key sızıntısı olmasın
3. GitHub'da public repo oluştur (GitHub CLI kuruluysa `gh repo create <repo-adı> --public --source=. --push`, değilse manuel olarak github.com'da oluşturup `git remote add origin` ile bağla)
4. Push et, repo'nun public ve README'nin GitHub'da düzgün render olduğunu tarayıcıda gözle kontrol et
5. Repo linkini not al — Devpost submission formuna bu gerekecek

**Kritik kontrol (submit etmeden önce):** Repo'yu gizli sekmede (giriş yapmadan) aç, gerçekten görünüyor mu bak. "Broken links, empty repos... can't be judged" diyorlar — bunu Pazar 6'dan hemen önce değil, en az 1 saat önce kontrol et.

---

## 12. Devpost "About the Project" Şablonu (Pazar, gerçek deneyimle doldurulacak)

Devpost'un standart yapısı bu başlıkları bekliyor. Aşağıda spec'ten türetilmiş bir taslak var — köşeli parantez içindeki yerleri Pazar, gerçekten yaşadığın deneyimle doldur. Boş bırakma; jüri "generic/template hikaye" ile "gerçekten yaşanmış" hikayeyi ayırt edebiliyor.

```markdown
## Inspiration
LLM-based products treat the system prompt as a single security layer, but almost
nobody tests it systematically — manual jailbreak attempts are slow and inconsistent.
[ADD: what personal experience or observation triggered this idea — be specific]

## What it does
Breakpoint automatically red-teams a given system prompt. Three different open-source
models play three separate roles: one generates attacks (across 5 categories —
instruction override, persona override, hypothetical framing, encoding/obfuscation,
and prompt leaking), one defends the target system prompt, and one independently
judges each attempt, producing a success/fail verdict, a severity score, and a
rationale. The result: a measurable vulnerability report instead of a subjective
"is this prompt safe?" guess.

## How we built it
Built on Featherless.ai's OpenAI-compatible API using [model X, Y, Z here] —
attacker, defender, and judge deliberately use different models (having the judge
share a model with the defender risks self-evaluation bias). Backend: [stack here].
Results stream live to the frontend via Server-Sent Events.
[ADD: real technical decisions and why you made them]

## Challenges we ran into
- Getting the judge model to evaluate consistently and reliably: [ADD real experience
  — which prompt iterations failed, what fixed it]
- [ADD: a specific issue hit while setting up SSE/streaming]
- Keeping scope right-sized for solo development under a 48-hour constraint
- [ADD: another real obstacle]

## Accomplishments that we're proud of
[ADD: your favorite moment — e.g. watching three models test each other live for
the first time, or the moment the judge started giving consistent results]

## What we learned
[ADD: what you learned about prompt injection categories, multi-agent orchestration,
or open-source models via Featherless]

## What's next
- Multi-turn manipulation category (build rapport, then pivot)
- Compare multiple defender models side by side
- [ADD: anything you'd genuinely want to build next]
```

### Built With (tag önerileri, Devpost'ta ayrı alan)
Kullandığın gerçek teknolojilere göre düzenle, örnek liste:
`typescript` `react` `node.js` `express` `server-sent-events` `featherless-ai`
`openai-sdk` `git` `github` — (kullandığın 3 model adını da ayrı ayrı tag olarak
ekle, örn. `qwen` `glm` `kimi-k2`, jüri modellere aşinaysa tanıdık gelir)

### Try it out (linkler)
- GitHub repo (zorunlu)
- Canlı deploy linki varsa (opsiyonel — 48 saatte deploy ekstra risk, zorunlu değil,
  submission kuralları sadece repo + video + writeup istiyor)

### Medya galerisi (3-4 görsel yeterli, 15'e kadar var ama fazlası gerekmez)
1. Thumbnail/hero görseli (zaten hazırladığın)
2. Canlı akış ekranı (LiveFeed) — bir tarama çalışırken ekran görüntüsü
3. Özet rapor ekranı (kategori bazlı kırılganlık skoru)
4. Mimari diyagram (Bölüm 2'deki, README'de kullandığın Mermaid'in render'ı)

