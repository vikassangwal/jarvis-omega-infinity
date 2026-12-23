import {test} from 'node:test';
import assert from 'node:assert/strict';
import {DatabaseSync} from 'node:sqlite';
import {readFileSync} from 'node:fs';
import {handle,scheduled,tick} from './edge.mjs';
function setup(){
 const db=new DatabaseSync(':memory:');db.exec(readFileSync(new URL('./schema.sql',import.meta.url),'utf8'));
 const env={WORKER_TOKEN:crypto.randomUUID(),SITE_HOSTS:'example.com',AI:{async run(model,p){return {response:'hello'}}},
  DB:{prepare(sql){const st=db.prepare(sql);return {bind(...a){return {
    first:()=>st.get(...a),all:()=>({results:st.all(...a)}),run:()=>({meta:st.run(...a)})}},all:()=>({results:st.all()})}}}};
 const waits=[];
 async function request(path='/api/jobs',data,token=env.WORKER_TOKEN){
  const r=await handle(new Request('https://jarvis.test'+path,{method:data?'POST':'GET',
   headers:{Authorization:'Bearer '+token,'Content-Type':'application/json'},body:data?JSON.stringify(data):undefined}),
   env,{waitUntil:p=>waits.push(p)},'dashboard');
  return {status:r.status,...await r.json()};
 }
 const add=async(extra={})=>request('/api/jobs',{kind:'work',task:'q',minutes:15,...extra});
 const finish=async()=>{await Promise.all(waits);return (await request()).jobs[0]};
 const due=(key,expired=false)=>{
  let j=JSON.parse(db.prepare('select data from jobs where id=?').get(key).data);
  j.due=0;if(expired)j.ends=0;
  db.prepare('update jobs set due=0,data=? where id=?').run(JSON.stringify(j),key);
 };
 return {db,env,request,add,finish,due};
}
test('reject unknown token, private host and bad interval',async()=>{
 const {request,add}=setup();
 assert.equal((await request('/api/jobs',null,'bad')).status,401);
 for(const url of ['http://example.com','https://localhost/','https://example.com@bad.example','https://127.0.0.1'])
   assert.equal((await add({url})).status,400);
 assert.equal((await add({minutes:1})).status,400);
});
test('chat via the same worker on both apps',async()=>{
 const {request}=setup();
 assert.equal((await request('/v1/chat/completions',{messages:[{role:'user',content:'hello'}],model:'jarvis'})).choices[0].message.content,'hello');
 assert.equal((await request('/v1/chat/completions',{messages:[],model:'wrong'})).status,400);
});
test('cron lease, pause/resume, expiry and removal',async()=>{
 const {add,request,finish,due,env}=setup();
 const j=await add();assert.equal(j.status,201);
 assert.equal((await finish()).result,'hello');
 const act=cmd=>request('/api/jobs/'+j.id+'/'+cmd,{});
 assert.equal((await act('pause')).phase,'paused');assert.equal((await act('resume')).phase,'plan');
 due(j.id);let calls=0;env.AI.run=async()=>{calls++;return {response:'two'}};
 await Promise.all([tick(env,j.id),scheduled(null,env)]);
 assert.equal(calls,1);assert.equal((await finish()).events.length,2);
 due(j.id,true);await scheduled(null,env);assert.equal((await finish()).phase,'expired');
 assert.equal((await act('remove')).removed,true);
});
test('cancel prevents an in-flight response from overwriting the stop',async()=>{
 const {env,add,request,finish}=setup();
 let release,started;const begin=new Promise(done=>started=done);
 env.AI.run=async()=>{started();return new Promise(done=>release=done)};
 const j=await add();await begin;await request('/api/jobs/'+j.id+'/stop',{});
 release({response:'late'});const last=await finish();assert.equal(last.phase,'stopped');assert.equal(last.result,undefined);
});
test('website deduplication and robots check',async t=>{
 const {env,add,finish,due}=setup();let exclude=false;
 t.mock.method(globalThis,'fetch',async url=>new Response(url.toString().endsWith('robots.txt')?(exclude?'User-agent: *\nDisallow: /':''):'hello'));
 const j=await add({kind:'watch',url:'https://example.com/'});
 await finish();due(j.id);await scheduled(null,env);assert.equal((await finish()).note,'Page unchanged');
 exclude=true;due(j.id);await scheduled(null,env);assert.match((await finish()).note,/Robots/);
});
test('approved R2 and Supabase archive, Pexels footage, no publishing',async t=>{
 const {request,env,add,finish}=setup();let archive;
 Object.assign(env,{SUPABASE_URL:'https://demo.supabase.co',SUPABASE_KEY:'mock',PEXELS_KEY:'mock',
  ARCHIVE:{put:async(k,v)=>{archive=JSON.parse(v)}}});
 env.AI.run=async()=>({response:'{"prompt":"rain","caption":"clouds"}'});
 t.mock.method(globalThis,'fetch',async(url,opts)=>{
  if(url.startsWith('https://api.pexels.com/'))return Response.json({videos:[{url:'https://www.pexels.com/video/rain/',user:{name:'demo'}}]});
  assert.equal(opts.headers.apikey,'mock');assert.ok(url.startsWith('https://demo.supabase.co/rest/v1/'));return new Response('');
 });
 const j=await add({kind:'reel'});await finish();
 const act=(cmd,confirm)=>request('/api/jobs/'+j.id+'/'+cmd,{confirm});
 assert.equal((await act('save','bad')).status,400);assert.equal(archive,undefined);
 await act('save','save');assert.equal(archive.caption,'clouds');
 assert.ok((await act('sync','sync')).synced);assert.equal((await act('stock','stock')).creator,'demo');
 assert.equal((await act('publish','publish')).status,400);
});
