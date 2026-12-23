import {handle,scheduled} from './edge.mjs';
import html from '../worker/index.html';

let ready;
function initialize(env) {
  if (!ready) ready = env.DB.prepare(
    'CREATE TABLE IF NOT EXISTS jobs (id TEXT PRIMARY KEY,data TEXT NOT NULL,due INTEGER NOT NULL,ends INTEGER NOT NULL,rev INTEGER NOT NULL DEFAULT 0)'
  ).run().catch(e=>{ready=undefined;throw e});
  return ready;
}

export default {
  async fetch(request,env,ctx) {
    if (new URL(request.url).pathname.startsWith('/api/jobs') && env.WORKER_TOKEN) await initialize(env);
    return handle(request,env,ctx,html);
  },
  async scheduled(event,env) {
    if (!env.WORKER_TOKEN) return;
    await initialize(env);
    await scheduled(event,env);
  }
};
