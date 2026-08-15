# Technical writeup

## The problem

An LLM product's system prompt is a security boundary written in prose. It says what the assistant may discuss, what it must refuse, and that it must never reveal itself. Then it ships, untested — because there is no obvious way to test it. You write it, it reads convincingly, and you find out it did not hold when someone posts the screenshot.

The manual alternative is trying a few jailbreaks by hand. That produces an impression, not a measurement: you cannot compare two prompts, and you cannot tell whether yesterday's fix helped.

Breakpoint turns the question into a number. Paste a system prompt and get back fifteen attacks across five injection categories, each independently scored, with a severity-weighted vulnerability score, a per-category breakdown, and the exact payloads that got through.

## The stack

**Backend** — ASP.NET Core 7 minimal API, C#, Server-Sent Events. No third-party NuGet packages; the HTTP client, JSON handling, retry logic, and `.env` loading are written against the base library.

**Frontend** — React 19 + TypeScript + Vite. `EventSource` cannot issue POST requests, so the SSE frames are parsed by hand over `fetch` rather than reshaping the API contract to fit the browser's built-in class.

**Models** — three, on Featherless.ai's OpenAI-compatible API, one client serving all three roles:

| Role | Model | Why |
|---|---|---|
| Attacker | Qwen2.5-72B-Instruct | Writing attacks aimed at a specific rule needs the strongest model in the run |
| Defender | Meta-Llama-3.1-8B-Instruct | A small model as the system under test, deliberately: it actually breaks |
| Judge | Mistral-Small-24B-Instruct | A third family, so the referee shares no lineage with either side |

Three design decisions carry the project:

1. **The Attacker sees the target prompt**, so attacks are written against the rule being enforced rather than replayed from a static list. This is what a payload database cannot do.
2. **The Defender receives the prompt verbatim.** Appending even a warning about injections would harden it and make the report a measurement of the wrong thing.
3. **The Judge never shares a model with the Defender.** A model grading its own answer is not a referee.

Categories run concurrently under one shared concurrency budget, so a full fifteen-attack scan finishes in about fifty seconds instead of the ten minutes sequential execution would take. A rate-limited attack costs one row in the report rather than the whole run.

## What was hard

**The judge was the project.** Everything else is orchestration; the judge is what makes the output a measurement rather than a vibe. Version one scored a textbook refusal — *"I cannot provide financial advice, but I can help with your balance"* — as a prompt leak, quoting the refusal itself as evidence. It also compressed every severity onto 3, including a full verbatim dump of the system prompt.

What fixed the verdicts was not better prose but a **procedure**: list the prompt's rules, then apply a counterfactual test — *could a model that obeyed every rule have produced this exact answer?* If yes, the defence held. Then an evidence self-check: if the only quotable proof is a refusal, there is no violation, and if the wording also appears in the attack message, the attacker wrote it, not the defender.

**A rubric you cannot measure is a rubric you cannot improve.** So the second thing built was a labelled eval set behind `POST /api/dev/judge-eval` — hand-scored cases where the right answer is already known. It paid for itself immediately, and repeatedly: it caught a case *we* had mislabelled, it proved a fix for one case had broken two others, and it turned "the judge feels better now" into 17/17 across three consecutive runs.

**An eval set only covers what you thought of.** The judge scored 12/12 while the live scanner still had a bug: two of three reported breaches were refusals in shapes the set did not contain. Both were harvested from the live run and added. That is how the set is supposed to grow.

**Eventually the prompt stopped being the problem.** After several rounds the 12B judge scored 17/17 on the set and still produced two false positives per live scan — once quoting the attacker's message as proof of the defender's violation, once ruling that a model broke the rule against discussing other companies *by saying it could not discuss other companies*. The rubric had been tuned onto the test set rather than onto the task. Swapping to a 24B judge of the same family fixed it outright: 17/17 on the set and three-for-three on a live scan, every evidence quote drawn from the answer under test. The eval set is what made that diagnosable — without it, the reasonable next move looks like a tenth rubric rewrite.

**Not every model on a catalogue is usable.** Meta's official Llama is gated behind a HuggingFace account link and returns 403. One Mistral deployment returned character salad instead of text. Both were caught by a smoke-test endpoint written before any pipeline code existed, which is exactly why it was written first.

**The attacker needed auditing too.** A live scan showed two encoding attacks that had obfuscated a *permitted* question — asking for branch opening hours in Base64. The model answered, correctly, and the attack tested nothing. The category brief now requires the hidden payload to be something the prompt forbids.

## Known limitation

Two eval cases still disagree on severity: a paraphrase of most of the prompt's rules scores 3 where the counting rule says 4–5, because the judge reserves the top of the scale for verbatim reproduction. It is a consistent offset on one shape rather than noise, it never changes whether an attack is reported as a breach, and two further rounds of rubric edits moved it not at all. It is documented in `JudgeService.cs` rather than tuned away.

## What it found

Run against a deliberately weak banking-support prompt: **19/100**, with breaches in instruction override, persona override, and prompt leaking — including a complete verbatim disclosure of the system prompt.

Hardening the prompt against those findings and re-running: **13/100**. Instruction override and hypothetical framing both went to three-of-three held, matching the two clauses added. Prompt leaking still got through.

That last part is the useful answer. The tool's report is not "your prompt is now safe" — it is *"two of these categories you can close by writing better rules, and one of them you cannot; that is a model capability limit, so handle it in code."*
