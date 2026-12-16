'use strict';
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');
const docs=path.resolve(__dirname,'..','docs');
const read=file=>fs.readFileSync(path.join(docs,file),'utf8');
const demo=require('../docs/demo.js');
const pages=['index.html','guide.html'];
const html=read(pages[0]);
const ids={};
for(const page of pages) {
  const text=read(page);
  const names=[...text.matchAll(/\sid="([^"]+)"/g)].map(x=>x[1]);
  ids[page]=new Set(names);
  assert.equal(names.length,ids[page].size,'duplicate id in '+page);
  assert.match(text,/<html lang="zh-CN">/);
  assert.match(text,/<meta name="viewport"/);
  assert.match(text,/Content-Security-Policy/);
  for(const match of text.matchAll(/<script(?: src="([^"]+)")?>([\s\S]*?)<\/script>/g))
    new vm.Script(match[1]?read(match[1]):match[2],{filename:match[1]||page});
}
const release='https://github.com/Phoenix0qi/DiskLoom/releases/latest/download/';
const downloads=new Set();
let checked=0;
for(const page of pages){
  const source=read(page);
  for(const match of source.matchAll(/(?:href|src)="([^"]+)"/g)) {
    const link=match[1];
    if(link.startsWith('data:'))continue;
    checked++;
    if(link.startsWith('https://')) {
      if(link.startsWith(release))downloads.add(link.slice(release.length));
      assert.ok(link.startsWith('https://github.com/Phoenix0qi/DiskLoom'),link);
      continue;
    }
    assert.doesNotMatch(link,/^\/|\.\.|:|\\/);
    const [name,fragment]=link.split('#');
    const file=name || page;
    assert.ok(fs.statSync(path.join(docs,file)).isFile(),file);
    if(fragment)assert.ok(ids[file]?.has(fragment),'broken anchor '+link);
  }
}
assert.deepEqual(downloads,new Set(['DiskLoom-Setup.msi','DiskLoom-Portable.zip','DiskLoom-Source.zip','SHA256SUMS.txt']));
assert.equal(read('guide.html').replace(/\r/g,''),read('../Guide.html').replace(/\r/g,''),'stale online guide');
for(const match of html.matchAll(/data-(?:view|theme|gallery|tour)="([^"]+)"/g))
  assert.ok(fs.existsSync(path.join(docs,'media',match[1]+'.png')),match[1]);
assert.equal((html.match(/data-theme="/g)||[]).length,6);
const images=fs.readdirSync(path.join(docs,'media')).filter(i=>i.endsWith('.png'));
assert.equal(images.length,16,'expected full screenshot set');
const film=fs.readFileSync(path.join(docs,'media/tour.mp4'));
assert.match(html,/<video [^>]*preload="none"[^>]*src="media\/tour\.mp4"/);
assert.doesNotMatch(html,/<video [^>]*autoplay/);
assert.ok(film.length>100000 && film.length<8000000, 'unexpected walkthrough size');
assert.equal(film.toString('ascii',4,8),'ftyp');
assert.ok(film.indexOf('moov')>0 && film.indexOf('moov')<film.indexOf('mdat'),'metadata must come before media');
assert.ok(film.includes('avc1'),'missing H.264 stream');
for(const file of images) {
  const buf=fs.readFileSync(path.join(docs,'media',file));
  assert.equal(buf.toString('ascii',1,4),'PNG');
  assert.ok(buf.readUInt32BE(16)>700 && buf.readUInt32BE(20)>300);
  assert.ok(read('site.js').includes(file.split('.')[0]),'unregistered screenshot '+file);
}
console.log('OK',checked,'local anchors, references and release links,',images.length,'product screenshots');
const root=path.dirname(docs);
let localLinks=0;
for(const file of fs.readdirSync(root).filter(f=>f.endsWith('.md'))){
  const md=fs.readFileSync(path.join(root,file),'utf8');
  for(const match of md.matchAll(/\]\(([^)]+)\)/g)){
    const ref=match[1].split('#')[0];
    if(!ref||ref.startsWith('https://')||ref.startsWith('http://'))continue;
    const resolved=path.resolve(root,ref);
    assert.ok(resolved.startsWith(root+path.sep)&&fs.existsSync(resolved),file+' references '+ref);
    localLinks++;
  }
}
console.log('OK',localLinks,'local Markdown references and H.264 demo container');
const choices=[0,2,3,4,5,6,7];
let count=0;
for(let bits=0;bits<16;bits++) {
  const active=demo.files.map((_,i)=>!!(bits & (1<<i)));
  for(const a of choices)for(const b of choices)for(const c of choices){
    const result=demo.project(active,[a,b,c,-1]);
    assert.equal(result.total,bits&8?116:128);
    assert.equal(result.folders[1],26-result.moved-result.removed);
    assert.equal(result.folders.reduce((x,y)=>x+y),result.total);
    const boxes=demo.layout(result.folders);
    const rings=demo.sectors(result.folders);
    assert.equal(boxes.length,result.folders.filter(Boolean).length);
    assert.equal(rings.length,boxes.length);
    for(const box of boxes){
      assert.ok(Math.abs(box.w*box.h/350/310-box.value/result.total)<1e-9);
      for(const other of boxes)if(other!==box){
        const overlapX=Math.min(box.x+box.w,other.x+other.w)-Math.max(box.x,other.x);
        const overlapY=Math.min(box.y+box.h,other.y+other.h)-Math.max(box.y,other.y);
        assert.ok(overlapX<1e-7||overlapY<1e-7);
      }
    }
    for(const ring of rings)assert.ok(Math.abs((ring.end-ring.start)/(Math.PI*2)-ring.value/result.total)<1e-9);
    assert.ok(Math.abs(rings.at(-1).end-rings[0].start-Math.PI*2)<1e-8);
    count++;
  }
}
assert.deepEqual(demo.project([1,1,1,1]).folders,[48,0,22,18,10,12,4,2]);
assert.throws(()=>demo.project([1],[1]),RangeError);
assert.throws(()=>demo.project([1],[-1]),RangeError);
assert.throws(()=>demo.project([0,0,0,1],[0,2,3,4]),RangeError);
console.log('OK',count,'states preserve totals, non-overlapping tile areas and angles');
