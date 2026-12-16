'use strict';
(() => {
  const one = s => document.querySelector(s);
  const all = s => [...document.querySelectorAll(s)];
  const media = name => 'media/'+name+'.png';
  const shots = {
    'map-0':'云白 · 按大小查看矩形图',
    rings:'星夜 · 从内向外查看目录层级',
    preview:'整理预演 · 并排查看矩形图',
    'preview-rings':'整理预演 · 并排查看环形图',
    home:'从首页打开本机文件夹与快照',
    types:'离线分析 · 目录的文件类型构成',
    detail:'查看选中文件的路径、大小和所在目录',
    queue:'待整理清单 · 核对四个候选项目',
    changes:'对比快照 · 本月增加了 18 GiB',
    insight:'本机分析 · 查看选中范围的统计信息',
    advice:'AI 建议 · 示例回复，未调用真实模型',
    'map-1':'陶砂 · 浅色矩形图','map-2':'花信 · 浅色矩形图','map-3':'星夜 · 深色矩形图',
    'map-4':'暮紫 · 深色矩形图','map-5':'石墨 · 深色矩形图'
  };
  const tourText={
    home:'拖入文件夹，或从首页选择要扫描的位置。',
    types:'按大小汇总 12 类文件。离线即可查看每个目录的组成。',
    detail:'图表和目录双向高亮，右侧显示选中项的路径与占比。',
    changes:'把两次扫描保存为压缩快照。拖入两份快照，核对大小变化，导出差异。'
  };
  function press(group,active){
    group.forEach(b=>b.setAttribute('aria-pressed',String(b===active)));
  }
  function reveal(el){
    el.classList.remove('reveal');
    void el.offsetWidth;
    el.classList.add('reveal');
  }
  function bindImages(dataset,selector){
    const buttons=all('[data-'+dataset+']');
    const image=one(selector);
    buttons.forEach((button,n)=>{
      button.addEventListener('click',()=>{
        const key=button.dataset[dataset];
        if(button.getAttribute('aria-pressed')==='true')return;
        press(buttons,button);
        image.alt=shots[key];
        image.src=media(key);
        reveal(image);
        if(dataset==='tour'){
          one('#tour-caption').textContent=tourText[key];
          one('.series').textContent='0'+(n+1)+' / 04';
        }
      });
      button.addEventListener('keydown',e=>{
        if(!['ArrowLeft','ArrowRight','ArrowUp','ArrowDown'].includes(e.key))return;
        e.preventDefault();
        const next=buttons[(buttons.length+n+(['ArrowLeft','ArrowUp'].includes(e.key)?-1:1))%buttons.length];
        next.focus(); next.click();
      });
    });
  }
  bindImages('view','#hero-img');
  bindImages('tour','#tour-img');
  bindImages('theme','#theme-img');
  const nav=one('#nav'), menu=one('.hamburger');
  function setMenu(open){
    nav.classList.toggle('open',open);
    menu.setAttribute('aria-expanded',String(open));
    menu.setAttribute('aria-label',open?'关闭导航':'展开导航');
  }
  menu.onclick=()=>setMenu(!nav.classList.contains('open'));
  document.addEventListener('click',e=>{if(!menu.contains(e.target))setMenu(false)});
  document.addEventListener('keydown',e=>{
    if(e.key==='Escape' && nav.classList.contains('open')) {setMenu(false); menu.focus()}
  });
  document.addEventListener('focusin',e=>{if(!e.target.closest('.site-header'))setMenu(false)});
  const links=all('#nav a[href^="#"]');
  function activeSection(){
    let current=null;
    for(const a of links){
      const rect=one(a.hash).getBoundingClientRect();
      if(rect.top<=innerHeight*.36 && rect.bottom>innerHeight*.36) current=a;
    }
    for(const a of links){
      if(a.classList.contains('active')!==(a===current)) {
        a.classList.toggle('active',a===current);
        if(a===current)a.setAttribute('aria-current','location');else a.removeAttribute('aria-current');
      }
    }
  }
  window.addEventListener('scroll',activeSection,{passive:true});
  activeSection();
  const film=one('#film'), play=one('#watch'), clip=one('#film video');
  play.addEventListener('click',event=>{
    if(typeof film.showModal!=='function'||event.ctrlKey||event.metaKey||event.shiftKey||event.altKey)return;
    event.preventDefault();
    film.showModal();
    document.body.classList.add('locked');
    one('#film-close').focus();
    clip.play().catch(()=>{ /* Manual controls remain available. */ });
  });
  one('#film-close').onclick=()=>film.close();
  film.addEventListener('click',event=>{if(event.target===film)film.close()});
  film.addEventListener('close',()=>{
    clip.pause();
    if(clip.readyState>0)clip.currentTime=0;
    document.body.classList.remove('locked');
    play.focus({preventScroll:true});
  });
  const viewer=one('#viewer'), large=one('#full-shot'), content=one('.viewer-content');
  const ids=Object.keys(shots);
  let index=0;
  function zoom(value){
    content.classList.toggle('full',value);
    one('[data-size]').setAttribute('aria-pressed',String(value));
    one('[data-size] span').textContent=value?'适应窗口':'原尺寸';
    content.scrollTop=0;content.scrollLeft=0;
  }
  function show(number){
    index=(number+ids.length)%ids.length;
    const key=ids[index];
    if(typeof viewer.showModal!=='function'){window.location.assign(media(key));return}
    zoom(false);
    one('#shot-title').textContent=shots[key];
    one('#viewer-count').textContent=(index+1)+' / '+ids.length;
    large.alt=shots[key];large.src=media(key);
    if(!viewer.open){viewer.showModal();document.body.classList.add('locked');one('[data-close]').focus()}
  }
  all('[data-zoom],[data-gallery]').forEach(button=>{
    button.onclick=()=>{
      const key=button.dataset.gallery || button.querySelector('img').getAttribute('src').split('/').pop().replace(/\.png$/,'');
      show(ids.indexOf(key));
    };
  });
  one('[data-close]').onclick=()=>viewer.close();
  one('[data-next]').onclick=()=>show(index+1);
  one('[data-prev]').onclick=()=>show(index-1);
  one('[data-size]').onclick=large.onclick=()=>zoom(!content.classList.contains('full'));
  viewer.addEventListener('close',()=>document.body.classList.remove('locked'));
  viewer.addEventListener('click',e=>{if(e.target===viewer)viewer.close()});
  viewer.addEventListener('keydown',e=>{
    if(e.key==='ArrowLeft'||e.key==='ArrowRight'){
      e.preventDefault();show(index+(e.key==='ArrowLeft'?-1:1));
    }
  });
  const {names,tones,original,defaults,project,layout,sectors}=window.demoData;
  const picks=all('.task input'), tasks=all('.task'), initialTargets=defaults.slice();
  const map=one('#demo-map'), ring=one('#demo-ring'), before=one('#before-chart'), after=one('#after-chart');
  let circle=false, drag=-1;
  const narrow=matchMedia('(min-width:391px) and (max-width:640px)');
  function svgNode(parent,name,attrs={},value){
    const el=document.createElementNS('http://www.w3.org/2000/svg',name);
    Object.entries(attrs).forEach(([k,v])=>el.setAttribute(k,v));
    if(value!=null)el.textContent=String(value);
    parent.append(el);
    return el;
  }
  function text(parent,x,y,size,weight,value){
    return svgNode(parent,'text',{x,y,'font-size':size,'font-weight':weight,'text-anchor':'middle','dominant-baseline':'central'},value);
  }
  function render(parent,values,changed){
    parent.replaceChildren();
    const ids=values.map((value,id)=>({id,value})).filter(e=>e.value);
    parent.setAttribute('aria-label',(parent===before?'整理前，':'预演后，')+ids.map(e=>names[e.id]+' '+e.value+' GiB').join('，'));
    const group=entry=>{
      const g=svgNode(parent,'g',{'data-folder':entry.id});
      svgNode(g,'title',{},names[entry.id]+' · '+entry.value+' GiB');
      return g;
    };
    const color=id=>changed.has(id)?tones[id]:circle?'#d9e1ef':'#e8edf6';
    if(!circle){
      for(const tile of layout(values)){
        const {id,x,y,w,h,value}=tile;
        const g=group(tile);
        svgNode(g,'rect',{class:'area',x:x+2,y:y+2,width:w-4,height:h-4,rx:7,fill:color(id)});
        const name=names[id],short=narrow.matches;
        const size=Math.min(short?23:15,(w-12)/name.length);
        const canLabel=size>=(short?16:10) && h>=size*2.6+8;
        const canSize=h>(short?30:19) && w>(short?42:33);
        if(canLabel)text(g,x+w/2,y+h/2-size*.75,size,600,name);
        if(canSize)text(g,x+w/2,y+h/2+(canLabel?size*.76:0),short?21:14,canLabel?500:600,w<(short?92:60)?value:value+' GiB');
      }
    }else{
      const point=(r,a)=>[175+Math.cos(a)*r,155+Math.sin(a)*r];
      for(const item of sectors(values)){
        const {id,value,start,end,center}=item;
        const big=end-start>Math.PI?1:0;
        const g=group(item);
        const d=['M',...point(149,start),'A',149,149,0,big,1,...point(149,end),'L',...point(72,end),'A',72,72,0,big,0,...point(72,start),'Z'].join(' ');
        svgNode(g,'path',{d,class:'area',fill:color(id),stroke:'#fff','stroke-width':3});
        const [x,y]=point(110,center);
        const short=narrow.matches;
        const label=end-start>(short ? .92 : .59);
        if(label)text(g,x,y-11,short?18:13,600,names[id]);
        if(end-start>(short ? .32 : .22))text(g,x,y+(label?10:0),short?19:13,600,short||!label?value:value+' GiB');
      }
      text(parent,175,148,narrow.matches?35:30,700,values.reduce((a,b)=>a+b,0));
      text(parent,175,180,narrow.matches?20:15,500,'GiB');
    }
  }
  function update(){
    const checked=picks.map(input=>input.checked);
    const result=project(checked,initialTargets);
    const changes=new Set([1]);
    checked.forEach((yes,i)=>{
      if(yes && initialTargets[i]>=0) changes.add(initialTargets[i]);
      if(initialTargets[i]>=0)tasks[i].querySelector('.target').textContent=names[initialTargets[i]];
    });
    render(before,original,changes);
    render(after,result.folders,changes);
    const rows=one('#folder-diff');
    rows.replaceChildren();
    result.folders.forEach((current,id)=>{
      const change=current-original[id];
      const tr=rows.insertRow();
      tr.classList.toggle('changed',change!==0);
      [names[id],original[id],current,change>0?'+'+change:change===0?'—':String(change)].forEach((value,k)=>{
        const cell=document.createElement(k===0?'th':'td');
        cell.textContent=String(value);
        if(k===0)cell.scope='row';
        tr.append(cell);
      });
      tr.onpointerenter=()=>highlight(id);
      tr.onpointerleave=()=>highlight(-1);
    });
    reveal(after);
    one('#download-size').textContent=result.folders[1]+' GiB';
    one('#after-total').textContent=result.total;
    const pieces=[];
    if(result.moved) pieces.push('移动 '+result.moved+' GiB');
    if(result.removed)pieces.push('回收 '+result.removed+' GiB');
    one('#demo-result').textContent=(pieces.length?'预演'+pieces.join('，'):'尚未选择操作')+'，下载目录剩余 '+result.folders[1]+' GiB。';
    one('#all').firstChild.textContent=checked.every(Boolean)?'取消全部预演 ':'预演全部 4 项 ';
    one('#all').setAttribute('aria-pressed',String(checked.every(Boolean)));
    press([map,ring],circle?ring:map);
  }
  function highlight(id) {
    all('.plot [data-folder]').forEach(node=>{
      const same=Number(node.dataset.folder)===id;
      node.classList.toggle('highlight',same);
      node.classList.toggle('faded',id>=0&&!same);
    });
  }
  picks.forEach(input=>input.addEventListener('change',update));
  one('#reset').onclick=()=>{
    picks.forEach((input,k)=>{input.checked=false;initialTargets[k]=defaults[k]});
    update();
  };
  one('#all').onclick=()=>{
    const value=!picks.every(input=>input.checked);
    picks.forEach(input=>input.checked=value);update();
  };
  map.onclick=()=>{circle=false;update()};
  ring.onclick=()=>{circle=true;update()};
  for(const chart of [before,after]){
    chart.addEventListener('pointerover',e=>highlight(Number(e.target.closest('[data-folder]')?.dataset.folder??-1)));
    chart.addEventListener('pointerleave',()=>highlight(-1));
  }
  tasks.forEach((row,id)=>{
    if(id===3){row.draggable=false;return}
    row.title='可拖到右侧图表的文件夹。键盘聚焦后按左右方向键选择目标。';
    const input=row.querySelector('input');
    input.setAttribute('aria-keyshortcuts','ArrowLeft ArrowRight');
    input.addEventListener('keydown',e=>{
      if(!['ArrowRight','ArrowLeft'].includes(e.key))return;
      e.preventDefault();
      const destinations=[0,2,3,4,5,6,7];
      const next=destinations.indexOf(initialTargets[id])+(e.key==='ArrowRight'?1:-1);
      initialTargets[id]=destinations[(next+destinations.length)%destinations.length];
      input.checked=true;update();
    });
    row.addEventListener('dragstart',e=>{
      drag=id;e.dataTransfer.setData('text/plain',names[initialTargets[id]]);
      e.dataTransfer.effectAllowed='move';
    });
    row.addEventListener('dragend',()=>{drag=-1;highlight(-1)});
  });
  function target(e) {
    const id=Number(e.target.closest('[data-folder]')?.dataset.folder??-1);
    return drag!==-1 && id>=0 && id!==1?id:-1;
  }
  after.addEventListener('dragover',e=>{
    const id=target(e);
    if(id>=0) {e.preventDefault();e.dataTransfer.dropEffect='move'}
    highlight(id);
  });
  after.addEventListener('drop',e=>{
    const id=target(e);
    if(id<0)return;
    e.preventDefault();initialTargets[drag]=id;picks[drag].checked=true;drag=-1;
    update();
  });
  after.addEventListener('dragleave',e=>{if(!after.contains(e.relatedTarget))highlight(-1)});
  narrow.addEventListener('change',update);
  update();
})();
