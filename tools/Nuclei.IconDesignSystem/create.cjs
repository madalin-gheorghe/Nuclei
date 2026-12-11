const fs=require('fs'),path=require('path'),crypto=require('crypto');
const root=path.resolve(__dirname,'../../design/nuclei-icons'),tokens=JSON.parse(fs.readFileSync(path.join(root,'tokens.json'),'utf8')),parts=JSON.parse(fs.readFileSync(path.join(root,'primitives/parts.json'),'utf8')),roundedX=require(path.join(root,'primitives/rounded-x.cjs'));
const args=Object.fromEntries(process.argv.slice(2).reduce((a,v,i,all)=>{if(v.startsWith('--'))a.push([v.slice(2),all[i+1]]);return a;},[]));
if(!args.name||!args.out||!['voxel-extractor','particle-extractor','preview','grid'].includes(args.recipe)||!['position','vector','count','values','none'].includes(args.glyph||'none'))throw Error('Use --name Name --recipe voxel-extractor|particle-extractor|preview|grid --glyph position|vector|count|values|none --out folder');
if(!/^[A-Za-z][A-Za-z0-9_]*$/.test(args.name))throw Error('Name must be an ASCII artwork identifier');
const glyph=args.glyph||'none',recipe=args.recipe;let nodes=[];
if(recipe==='grid'){if(glyph!=='none')throw Error('Start grid recipes with glyph none; add reviewed data explicitly');nodes=[...parts.grid];}
else{
 nodes=[...(recipe==='particle-extractor'?parts.particleCarrier:recipe==='voxel-extractor'?parts.voxelCarrier:parts.eye)];
 if(recipe==='preview')nodes=nodes.map(n=>n.replace('fill="gh:AnalysisShine"','fill="gh:Shine"'));
 const particle=recipe==='particle-extractor',preview=recipe==='preview';
 if(glyph==='position')nodes.push(roundedX(preview?12:particle?11.7:10.3,preview?12:particle?12.4:9.7,preview?5:7.6,preview?1.5:2,tokens.palette.data));
 else if(glyph!=='none'){
  let marks=[...(glyph==='vector'?(particle?parts.particleVector:parts.voxelVector):glyph==='count'?parts.count:parts.values)];
  const dx=glyph==='count'&&!particle?-1.4:glyph==='values'&&particle?1.05:0,dy=glyph==='count'&&!particle?-2.7:glyph==='values'&&particle?2.15:0;
  marks=marks.map(s=>s.replace(/\bd="([^"]+)"/,(_,d)=>{let i=0;return 'd="'+d.replace(/-?(?:\d*\.)?\d+/g,v=>{const axis=i++%2;let n=Number(v)+(axis===0?dx:dy);if(preview)n=12+(n-12)*.65;return String(Number(n.toFixed(5)));})+'"';}));nodes.push(...marks);
 }
 if(!preview)nodes.push(...parts.extractionArrow);
}
const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24"><title>${args.name}</title>\n${nodes.join('\n')}\n</svg>\n`;
const out=path.resolve(args.out),file=path.join(out,args.name+'.svg');fs.mkdirSync(out,{recursive:true});if(fs.existsSync(file))throw Error('Source already exists; edit the existing draft explicitly');fs.writeFileSync(file,svg);
fs.writeFileSync(path.join(out,args.name+'.design.json'),JSON.stringify({name:args.name,designSystemVersion:tokens.version,recipe,glyph,paleMix:tokens.paleMix,approval:'draft; visual comparison required',sourceSha256:crypto.createHash('sha256').update(svg).digest('hex').toUpperCase()},null,2));
console.log('Created draft '+file);
