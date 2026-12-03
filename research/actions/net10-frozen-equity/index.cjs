const {spawnSync} = require('node:child_process');
const result = spawnSync('python', ['-m', 'research.owner_net10_frozen_equity_supplement', 'evaluate',
  '--work', process.env.MXM_NET10_EQUITY_WORK, '--partition', process.env.MXM_NET10_FROZEN_PARTITION], {stdio: 'inherit', env: process.env});
if (result.error) throw result.error;
process.exit(result.status === null ? 1 : result.status);
