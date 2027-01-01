# R0 — Amendament A1 la preînregistrare (declarat ÎNAINTE de orice calcul)

- Scris: 2026-12-31 15:11:31 EET (Europe/Bucharest). Lock: LOCK_ABSENT. Preînregistrarea de bază: `team/quant-r0-feasibility-prereg.md` sha256 d73f976fb7f69f956c8ebbc5edf5cd2c813f6874372bec9ec4cd0686b9bcd3a2 (15:09:11 EET), neschimbată.
- Sursă: DIRECTOR ask-gip7f2; `team/coordinator-e517-e640-verification.md` sha256 a1728375a01969dc5fc8672475158d36fb33822f7015d2be1ff5bf0b53166b7f (E539 L57/L209, E557 L75/L227, E558 L76/L228, E560 L78/L230).
- Până la acest moment s-au făcut doar sondaje de disponibilitate a datelor (HTTP 200/503), niciun calcul de distribuție sau fezabilitate.

## A1.1 DD efectiv utilizabil (blocaj prin granularitate, E557/E558)
Cod citit (origin/main 1ea8f6b2):
- `src/Mxm.Core/NativeContinuousRiskAllocator.cs:375-376`: `FloorFraction = 0.70m`, `SafetyBufferFraction = 0.02m`; `:418` `FloorEur = 0.70·Peak + 0.02·Peak` ⇒ f_Core = 0,72.
- `research/AnnualMonetaryBook/JointCycleCapital.cs:152-153`: `global = .299m*peak-(peak-equity)-reserved`; `budget = Math.Min(equity*.10m, global)` ⇒ f_AMB = 0,701 și plafon 10 %·E.
Definiție: o ofertă pe instrumentul i e admisibilă doar dacă WCL_min(i) ≤ B(E,P) = min(κ·E, E − f·P − R_rezervat) (κ = 0,10 pentru AMB; κ = ∞ pentru alocatorul Core, unde se aplică plafonul de factor 0,40·cameră).
- Blocaj definitiv pe i (la flat, R=0) ⇔ E − f·P < WCL_min(i) ⇔ DD_curent = 1 − E/P > **DD_eff(i,P) = (1 − f) − WCL_min(i)/P**.
- Universal: blocaj total ⇔ DD_curent > DD_eff^univ(P) = (1 − f) − min_i WCL_min(i)/P.
- Plafonul κ: și E < WCL_min(i)/κ blochează i.
Calcul: DD_eff(i,P) pentru fiecare instrument, f ∈ {0,72; 0,701}, P ∈ {300, 325,18 (E558), 350, 400}, WCL_min pe grila de stop {0,5; 1; 2; 3}·σ_H + gap floor, H ∈ {M15…D1}. Reproducere de control E558: E = 237,0939230428, P = 325,1836047152 ⇒ B = min(23,709; E − 0,701·P) = 9,1402 EUR (trebuie reprodus la 1e−6).
Absorbție: blocajul e o stare absorbantă (fără tranzacții, equity nu mai crește; doar swap/nimic). Probabilitatea de blocaj definitiv în 12 luni = P(min_t (E_t − f·P_t) < min_i WCL_min(i)) în același Monte Carlo din prereg §8 (20 000 de ani, K cicluri/an, P&L per ciclu N·(0,798·IC·σ − c) + N·σ·ε cu ε bootstrap fat-tail), pentru IC ∈ {0; 0,02; 0,04; IC*}; o cale blocată nu mai produce cicluri ⇒ HARD21 eșuează în toate săptămânile rămase. Se raportează P(blocaj ≤ 12 luni) și timpul median până la blocaj.
Incompatibilitate parțială (dacă reiese): se scrie formal ca „DD utilizabil efectiv < 30 % OWNER din cauza granularității min-lot: DD_eff = (1−f) − WCL_min/P”, cu valorile numerice; NU se propune relaxarea floor-ului.

## A1.2 Referințe obligatorii (comparație explicită în raport)
- HARD21 istoric: 45/51 de săptămâni cu zero cicluri, deficit 965 de cicluri față de 21/săpt (DIRECTOR ask-gip7f2; E557 context).
- E560: câștig mediu 0,973531 / pierdere medie 1,142696 (raport 0,851960) ⇒ prag win-rate 53,997 %, realizat 46,173 % (392 cicluri, 181/211). Se compară cu p*(W,L) din prereg §7.3: p* = (L + c)/(W + L).
- E539: prognoza la fill +272,889974 EUR vs NET realizat −70,173125 EUR pe 326 cicluri (raport de supraestimare); se folosește ca factor de shrink empiric al IC-ului prognozat: NET_realizat/NET_prognozat.
Constrângerile OWNER rămân neschimbate.
