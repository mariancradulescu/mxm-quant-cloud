# REASSEMBLE economic.json

Original file split deterministically with: split -b 95m -d -a 3 economic.json economic.json.part
Reassemble: cat economic.json.part* > economic.json && sha256sum economic.json

whole sha256: d77603ad36b989b4aa2c3a53dfa3c4323401c4553cb9ecc43793f541f17c45c9  economic.json

e748752b53f209a4320b20e0d7db38fbbc5bf08b9128f6a5ff4d27f89f036936  economic.json.part000
62623198eb0292a29ce56df74feb7e216c8895de58ac36d0d5af3ad1255297f4  economic.json.part001
