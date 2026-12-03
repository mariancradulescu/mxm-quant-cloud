// Official @actions/artifact client, authenticated by the normal local JS action
// runtime. Never inspect, print, persist or expand credentials or token scopes.
const fs = require('node:fs');
const path = require('node:path');
const {DefaultArtifactClient} = require(path.join(process.env.MXM_ARTIFACT_SDK, 'node_modules/@actions/artifact'));
(async () => {
  const [folder, name, receipt] = process.argv.slice(2);
  const root = path.resolve(folder);
  const names = fs.readdirSync(root);
  if (!names.includes('manifest.sealed') || !names.includes('checkpoint-receipt.json') ||
      names.some(n => !/^(part-\d+\.sealed|manifest\.sealed|checkpoint-receipt\.json)$/.test(n)))
    throw new Error('SEALED_FRONTIER_FILE_ALLOWLIST');
  const result = await new DefaultArtifactClient().uploadArtifact(name, names.map(n => path.join(root,n)), root,
    {retentionDays:90, compressionLevel:0});
  if (!result.id || !result.digest) throw new Error('DURABLE_ARTIFACT_IDENTITY_REQUIRED');
  fs.writeFileSync(receipt, JSON.stringify({Name:name, ArtifactId:result.id, Size:result.size,
    Digest:result.digest, RunId:process.env.GITHUB_RUN_ID, OriginalRunId:'47039569231',
    Orders:0, CloudActivated:false, CloudAutonomousRecoveryCertified:false})+'\n');
  console.log('ORIGINAL_DURABLE_FRONTIER_PUBLISHED', name, result.id, result.digest);
})().catch(error => { console.error(error.message); process.exitCode=1; });
