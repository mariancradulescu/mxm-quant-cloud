# CLI-01: identitatea workerului oficial, fără pornirea algoritmului

Această etapă distinctă identifică fișierele workerului din aceeași imagine oficială fixată:
`ghcr.io/spotware/ctrader-console@sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad`.

Execuția anterioară #47778025568 certifică domeniul declarat al compilatorului offline și generarea produsului/Core .NET10 și .algo. Nu a executat workerul sau OnStart și nu a certificat izolarea acreditărilor pentru worker.

Noul program creează un container oprit, fără mount-uri, fără rețea și fără capabilități, apoi citește filesystem-ul imaginii prin export. Containerul nu este pornit. Se conservă SHA-256, runtimeconfig, metadatele PE ale ansamblurilor worker și inventarul runtime-urilor instalate. Un SDK10 nu este folosit pentru a certifica un worker6. Prezența mai multor versiuni se raportează individual; o configurație alternativă nu este eliminată prin agregare.

Testele disting compilator10/worker6, declarație10 fără dovadă de execuție, absență/ambiguitate și operațiuni Docker interzise. Nu se rulează run/start/exec, cBot, OnStart, autentificare, cont, backtest sau optimizare. AUTHENTICATE_ONLY v7 rămâne neschimbat; nicio acreditare reală nu este utilizată și nicio autoritate nu este extinsă.

Dovada statică este o premisă concretă pentru executorul distinct: identifică exact binarul și runtime-ul asupra cărora trebuie aplicate controalele cu fixture-uri sintetice. Nu înlocuiește izolarea workerului efectiv, probele OnStart autorizate separat, paritatea Core–Replay–Cloud, reconstrucția integrală sau calificarea economică. CLI-01 rămâne P0 până la aceste dovezi.

Toate rezultatele, inclusiv declarațiile incompatibile ori incomplete, sunt conservate în branch-ul de evidență al execuției. Registrul unic al celor 26 de probleme este singurul registru de stadiu.
