/* A synthetic copy of the application's built-in data. No file or network APIs. */
(function (scope) {
  'use strict';
  const original = [40,26,22,16,10,8,4,2];
  const names = ['旅行影像','下载','摄影图库','设计项目','项目备份','声音素材','学习资料','代码仓库'];
  const tones = ['#9aafff','#ffb494','#82d2e6','#bca8f7','#f5ce82','#8bd8c5','#f7abc9','#a4c8fb'];
  const files = [8,4,2,12];
  const defaults = [0,5,3,-1];
  const sum = values => values.reduce((a,b)=>a+b,0);
  function project(checked, targets=defaults) {
    const folders = original.slice();
    let moved=0,removed=0;
    files.forEach((size,n)=>{
      if(!checked[n]) return;
      const target=targets[n];
      if(target===-1 && n===3) removed+=size;
      else {
        if(n===3 || target===1 || !Number.isInteger(target) || target<0 || target>=folders.length)
          throw new RangeError('Unknown folder');
        folders[target]+=size;
        moved+=size;
      }
      folders[1]-=size;
    });
    return {folders,moved,removed,total:sum(folders)};
  }
  function layout(values, width=350, height=310) {
    const rects=[];
    const nodes=values.map((value,id)=>({id,value})).filter(e=>e.value>0).sort((a,b)=>b.value-a.value || a.id-b.id);
    function split(items, x,y,w,h) {
      if(items.length===1) { rects.push({...items[0],x,y,w,h});return; }
      if(items.length===0) return;
      const total=sum(items.map(e=>e.value));
      let stop=1, part=items[0].value;
      while(stop<items.length-1 && Math.abs(part+items[stop].value-total/2)<Math.abs(part-total/2))
        part+=items[stop++].value;
      const share=part/total;
      const dx=w>=h?w*share:w,dy=w>=h?h:h*share;
      split(items.slice(0,stop), x,y,dx,dy);
      if(w>=h) split(items.slice(stop), x+dx,y,w-dx,h);
      else split(items.slice(stop), x,y+dy,w,h-dy);
    }
    split(nodes,0,0,width,height);
    return rects;
  }
  function sectors(values) {
    const total=sum(values);
    let angle=-Math.PI/2;
    return values.map((value,id)=>{
      const start=angle;
      angle+=value/total*Math.PI*2;
      return {id,value,start,end:angle,center:(start+angle)/2};
    }).filter(e=>e.value>0);
  }
  const demo={names,tones,original,files,defaults,project,layout,sectors};
  if(typeof module==='object' && module.exports) module.exports=demo;
  else scope.demoData=demo;
})(globalThis);
