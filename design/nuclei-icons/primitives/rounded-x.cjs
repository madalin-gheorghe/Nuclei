const round=n=>Number(n.toFixed(5));
function roundedX(cx,cy,span,width,fill,stroke=null,strokeWidth=null){
 const a=span/Math.SQRT2,b=width/2,c=Math.SQRT1_2,points=[[-b,-a],[b,-a],[b,-b],[a,-b],[a,b],[b,b],[b,a],[-b,a],[-b,b],[-a,b],[-a,-b],[-b,-b]].map(([x,y])=>[cx+(x-y)*c,cy+(x+y)*c]);
 const rounded=points.map((v,i)=>{const prev=points[(i+11)%12],next=points[(i+1)%12],lp=Math.hypot(prev[0]-v[0],prev[1]-v[1]),ln=Math.hypot(next[0]-v[0],next[1]-v[1]),trim=Math.min(width*.45,lp*.45,ln*.45);const incoming=v.map((q,k)=>q+(prev[k]-q)*trim/lp),outgoing=v.map((q,k)=>q+(next[k]-q)*trim/ln);return {v,incoming,outgoing};});
 const p=q=>q.map(round).join(' ');let d='M '+p(rounded[0].incoming);
 for(let i=0;i<12;i++){const {v,incoming,outgoing}=rounded[i];if(i)d+=' L '+p(incoming);const c1=incoming.map((q,k)=>q+(v[k]-q)*2/3),c2=outgoing.map((q,k)=>q+(v[k]-q)*2/3);d+=' C '+p(c1)+' '+p(c2)+' '+p(outgoing);}d+=' Z';
 return `<path d="${d}" fill="${fill}"${stroke?` stroke="${stroke}" stroke-width="${strokeWidth}"`:''}/>`;
}
module.exports=roundedX;
