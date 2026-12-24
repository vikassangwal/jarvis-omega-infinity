import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {Miniflare, Response, convertV4MiniflareOptions} from 'miniflare';
import {setTimeout as delay} from 'node:timers/promises';
import {randomUUID} from 'node:crypto';

// Exercise workerd, D1 and HTMLRewriter. Only external provider responses use fixtures.
const text=file=>readFileSync(file,'utf8');
const source=text('cloud/edge.mjs').replace('j.note=e instanceof Invalid', 'console.error(String(e));j.note=e instanceof Invalid').replaceAll('export async function','async function')
  + '\nconst html='+JSON.stringify(text('worker/index.html'))+';\n'
  + text('cloud/worker.mjs').replace(/^import .*$/gm,'');
const token=randomUUID();
let modelCalls=0;
const mf=new Miniflare(convertV4MiniflareOptions({
  modules:true,script:source,compatibilityDate:'2026-11-01',d1Databases:['DB'],
  bindings:{WORKER_TOKEN:token, MODEL_BASE:'https://model.example/v1',MODEL_ID:'fixture',SITE_HOSTS:'example.org'},
  outboundService:async req=>{
    const url=new URL(req.url);
    if(url.href==='https://example.org/robots.txt')return new Response('User-agent: *\nAllow: /');
    if(url.href==='https://example.org/news')return new Response('<h1>Local bulletin</h1><script>hidden_content</script><style>hidden_content</style>',{headers:{'content-type':'text/html'}});
    if(url.href==='https://model.example/v1/chat/completions'){
      const {messages}=await req.json();
      const data=JSON.parse(messages.at(-1).content);
      if(data.page?.includes('Local bulletin')&&!data.page.includes('hidden_content')){
        modelCalls++;
        return Response.json({choices:[{message:{content:'Page received'}}]});
      }
    }
    return new Response('Unexpected request',{status:400});
  }
}));
const api=async(path='',body,tokenValue=token)=>{
  const r=await mf.dispatchFetch('https://example.test/api/jobs'+path,{
    method:body?'POST':'GET',headers:{authorization:'Bearer '+tokenValue,'content-type':'application/json'},
    body:body?JSON.stringify(body):undefined});
  return {status:r.status,body:await r.json()};
};
try{
  const ui=await mf.dispatchFetch('https://example.test/');
  assert.match(await ui.text(),/Jarvis One/);
  assert.equal((await api('',null,'invalid')).status,401);
  const add=await api('',{kind:'watch',url:'https://example.org/news',minutes:15,task:'Summarize the headline'});
  assert.equal(add.status,201);
  const id=add.body.id;
  const current=async()=>(await api()).body.jobs.find(j=>j.id===id);
  let j;
  for(let t=0;t<80;t++){j=await current();if(j.runs)break;await delay(100)}
  assert.equal(j.result,'Page received',JSON.stringify(j));
  assert.equal(modelCalls,1);
  const db=await mf.getD1Database('DB');
  const worker=await mf.getWorker();
  async function advance(expire){
    const state=await current();
    state.due=0;
    if(expire)state.ends=0;
    await db.prepare('UPDATE jobs SET data=?, due=0, ends=? WHERE id=?').bind(JSON.stringify(state),state.ends,id).run();
    await worker.scheduled({cron:'*/5 * * * *'});
    return await current();
  }
  assert.equal((await advance(false)).note,'Page unchanged');
  assert.equal(modelCalls,1);
  assert.equal((await advance(true)).phase,'expired');
  assert.equal((await api('/'+id+'/remove',{})).body.removed,true);
  assert.equal((await api()).body.jobs.length,0);
  console.log('workerd PASS: authentication, page extraction, D1, scheduled recheck, deduplication, simulated 24-hour expiry and removal');
}finally{await mf.dispose()}
