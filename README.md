# Manifest receipt-only: custodie în mariancradulescu/mxm-custody-data

74 de artefacte GitHub Actions NON_REPRODUCIBLE (ciphertext, zip-uri originale neschimbate) sunt păstrate ca Release assets în repo-ul privat mariancradulescu/mxm-custody-data, în release-urile custody-nonrepro-expiring-2027-02 (67) și custody-nonrepro-expiring-2027-03 (7).
Acest branch NU conține payload. Pentru fiecare artefact: id, run, tag, asset, sha256 (= digestul API al artefactului original), mărime, digestul API al asset-ului și sha256 la re-descărcare. Rezultatul verificării e în RELEASES_MANIFEST.tsv. decrypted=false.

## Adăugare 2026-12-31: ancorele lanțului frontierelor
Release custody-frontier-parents-expiring-2027-03 din mxm-custody-data conține 6 artefacte: părinții S0/S1/S2 (15687874301, 15693037976, 15694186980) și intrările soft-regime-S0/S1/S2-sealed (15647853590, 15649695416, 15649841350). Zip-urile originale sunt împărțite determinist în părți < 2 GiB (split -b 1900m -d -a 3), cu <id>-REASSEMBLE.txt. Detaliile sunt în PARENTS_MANIFEST.tsv: sha256 pe parte (digestul API = re-descărcare) și sha256 al întregului reasamblat din re-descărcare (= digestul original). Fără payload pe această ramură. decrypted=false.
