// Standalone local preview for the GitHub Pages project path. No dependencies.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const http = require('node:http');
const root = fs.realpathSync(path.join(__dirname,'..','docs'));
const types = {'.html':'text/html; charset=utf-8','.png':'image/png','.mp4':'video/mp4','.svg':'image/svg+xml','.css':'text/css; charset=utf-8','.js':'text/javascript; charset=utf-8'};
const port = Number(process.argv[2]) || 8173;
http.createServer((req,res)=>{
  res.setHeader('Cache-Control','no-cache');
  res.setHeader('X-Content-Type-Options','nosniff');
  if (!['GET','HEAD'].includes(req.method)) {res.writeHead(405).end(); return;}
  try {
    const url = new URL(req.url,'http://127.0.0.1');
    if(url.pathname==='/'||url.pathname==='/DiskLoom') {
      res.writeHead(302,{Location:'/DiskLoom/'}).end();return;
    }
    const name = url.pathname==='/DiskLoom/'?'index.html':url.pathname.slice('/DiskLoom/'.length);
    if(!url.pathname.startsWith('/DiskLoom/') || !/^(media\/)?[a-z0-9-]+\.[a-z0-9]+$/.test(name))throw Error();
    const file = fs.realpathSync(path.join(root,name));
    const mime=types[path.extname(file)];
    if(!file.startsWith(root+path.sep)||!mime)throw Error();
    if(mime==='video/mp4'){
      const size=fs.statSync(file).size;
      const request=req.headers.range;
      let start=0,end=size-1;
      res.setHeader('Accept-Ranges','bytes');
      if(request){
        const match=/^bytes=(\d*)-(\d*)$/.exec(request);
        const fail=()=>res.writeHead(416,{'Content-Range':'bytes */'+size}).end();
        if(!match||!(match[1]||match[2])){fail();return}
        if(!match[1])start=Math.max(0,size-Number(match[2]));
        else{
          start=Number(match[1]);
          if(match[2])end=Math.min(end,Number(match[2]));
        }
        if(!Number.isSafeInteger(start)||start>end){fail();return}
        res.setHeader('Content-Range','bytes '+start+'-'+end+'/'+size);
      }
      res.writeHead(request?206:200,{'Content-Type':mime,'Content-Length':end-start+1});
      if(req.method==='HEAD')res.end();
      else{
        const stream=fs.createReadStream(file,{start,end});
        stream.on('error',()=>res.destroy());
        res.once('close',()=>stream.destroy());stream.pipe(res);
      }
      return;
    }
    const data=fs.readFileSync(file);
    res.writeHead(200,{'Content-Type':mime,'Content-Length':data.length});
    res.end(req.method==='GET'?data:undefined);
  } catch { res.writeHead(404).end('Not found'); }
}).listen(port,'127.0.0.1',()=>console.log('http://127.0.0.1:'+port+'/DiskLoom/'));
