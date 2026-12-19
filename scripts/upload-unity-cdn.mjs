// Entry point discovered by release_minigame.mjs. Keep COS paths, authentication,
// both WXGameKit filenames and the size limit in the project's single uploader.
import { execFileSync } from 'node:child_process';
import { existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('../', import.meta.url));
const options = { cwd: root, stdio: 'inherit' };
if (existsSync(new URL('../wechat-minigame/minigame/game.js', import.meta.url))) {
  execFileSync(process.execPath, ['Tools/wechat/verify-launch.mjs', '--export'], options);
  execFileSync(process.execPath, ['Tools/wechat/verify-club.mjs'], options);
}
execFileSync('python3', ['-u', 'Tools/upload_cdn.py', ...process.argv.slice(2)], options);
