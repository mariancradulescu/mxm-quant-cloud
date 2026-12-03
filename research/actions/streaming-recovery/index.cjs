const {spawnSync} = require('node:child_process');
const r = spawnSync('python', ['-m', 'research.owner_streaming_frontier_recovery', 'evaluate',
  '--work', process.env.MXM_STREAMING_WORK, '--cost', process.env.MXM_STREAMING_COST], {stdio: 'inherit', env: process.env});
if (r.error) throw r.error;
process.exit(r.status === null ? 1 : r.status);
