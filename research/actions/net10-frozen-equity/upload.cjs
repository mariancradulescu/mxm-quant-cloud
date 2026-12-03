// Official artifact client inside the ordinary authenticated JS action runtime.
// Only completed public financial proofs are allowed; never private checkpoints.
const fs = require('node:fs');
const path = require('node:path');
const {DefaultArtifactClient} = require(path.join(process.env.MXM_ARTIFACT_SDK, 'node_modules/@actions/artifact'));
(async () => {
  const [folder, name, receipt] = process.argv.slice(2);
  const root = path.resolve(folder);
  const names = fs.readdirSync(root);
  const allowed = /^S[01]-[01]-[A-Z0-9_]+-equity\.json\.net10-(baseline|supplement)\.json(\.residual\.json)?$/;
  if (!names.includes('book-receipt.json') || names.some(n => n !== 'book-receipt.json' && !allowed.test(n)))
    throw new Error('PUBLIC_FROZEN_BOOK_PROOF_ALLOWLIST');
  const result = await new DefaultArtifactClient().uploadArtifact(name, names.map(n => path.join(root,n)), root,
    {retentionDays:90, compressionLevel:0});
  if (!result.id || !result.digest) throw new Error('PUBLIC_PROOF_ARTIFACT_IDENTITY_REQUIRED');
  fs.writeFileSync(receipt, JSON.stringify({Name:name, ArtifactId:result.id, Size:result.size,
    Digest:result.digest, RunId:process.env.GITHUB_RUN_ID, OriginalPoliciesReplayed:0, SourceBrokerRequests:0,
    Orders:0, CloudActivated:false, FullCloudReconstructionCertified:false})+'\n');
  console.log('NET10_FROZEN_BOOK_PROOF_PUBLISHED', name, result.id, result.digest);
})().catch(error => { console.error(error.message); process.exitCode=1; });
