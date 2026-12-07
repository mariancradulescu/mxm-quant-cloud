# CLI-01: contractul CLI părinte–worker de compilare, fără acreditări

Continuă dovada pornirii standalone #47795486577. Scop distinct: se lansează CLI oficial în imaginea fixată, exclusiv cu comenzile --commands, metadata și build. Nu se lansează run/backtest/optimize/auth/account și nu se execută OnStart. AUTHENTICATE_ONLY v7 este neschimbat.

Un cBot minimal net10 este numai compilat în fixture. OnStart conține o excepție explicită; niciun ordin sau cont nu există în sursă. Pregătirea pachetului public oficial 1.0.21, cu SHA fixat, este separată de CLI-ul offline și nu primește fixture-ul privat. Inputul .algo este tehnic și necalificat; nu este produs final.

Hook-ul .NET documentat anterior observă procesele, CLR-ul efectiv și încărcările de ansambluri în părintele CLI și copiii săi. Fiecare comandă conservă separat martorii pe PID. Se folosește un fișier și un mediu exclusiv sintetice pentru a verifica dacă izolarea demonstrată standalone se transferă sau nu lansării oficiale din părinte. Această etapă este instrumentare, nu o certificare de izolare: orice vizibilitate a canarului în copil se păstrează ca deficiență concretă. Nu se introduce acreditare reală.

Un build embedded nereușit rămâne nereușit și este raportat cu mesajul exact; SDK build reușit nu îl înlocuiește. Un worker absent în trace nu demonstrează absența capabilității. Contractul de compilare nu certifică workerul de execuție a algoritmului, IPC-ul autentificat, OnStart, Grid/Genetic/GetFitness sau Cloud. Toate aceste verdicte rămân false/necalificate până la dovezi distincte și autoritatea necesară.
