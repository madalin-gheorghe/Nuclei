// Explicit maintenance step after an authorized design-system version review.
const fs=require('fs'),path=require('path'),crypto=require('crypto');
const repo=path.resolve(__dirname,'../..'),file=path.join(repo,'design/nuclei-icons/approved-family.json'),data=JSON.parse(fs.readFileSync(file,'utf8'));
data.frozenInputs=['tokens.json','font-glyphs.json','primitives/parts.json','primitives/rounded-x.cjs'].map(p=>{const relative='design/nuclei-icons/'+p;return {path:relative,sha256:crypto.createHash('sha256').update(fs.readFileSync(path.join(repo,relative))).digest('hex').toUpperCase()};});
fs.writeFileSync(file,JSON.stringify(data,null,2));
