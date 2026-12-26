const fs=require('node:fs');
const {chromium}=require(require.resolve('playwright', {
  paths: [__dirname, require('node:path').join(require('node:os').homedir(),
    '.cache', 'codex-runtimes', 'codex-primary-runtime', 'dependencies', 'node')]
}));
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const repo = path.resolve(__dirname, '../..');
const run = path.join(repo, 'development/gh2-validation/scratch/menu-parity-20261202');
fs.mkdirSync(run, {recursive:true});
(async()=>{
 const browser=await chromium.launch({executablePath:'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',headless:true});
 try{
  const page=await browser.newPage({viewport:{width:1440,height:1100}});
  await page.goto(pathToFileURL(path.join(repo, 'docs/Nuclei_Exceptions_Review.html')).href);
  if(await page.locator('.card').count()!==2)throw Error('Expected menus and extractor cards');
  if(await page.locator('.menu div').allTextContents().then(x=>x.map(s=>s.trim().replace(/^✓\s*/, '')).join('|'))!=='Minimum|Maximum|Average')throw Error('Menu choices incorrect');
  if(await page.locator('details[open]').count()!==0)throw Error('Evidence should start collapsed');
  await page.screenshot({path:path.join(run, 'exceptions-report.png'),fullPage:true});
  await page.screenshot({path:path.join(run, 'exceptions-overview.png')});
  await page.locator('summary').first().click();
  if(!await page.locator('details').innerText().then(s=>s.includes('interface-menuall-5152e9809a7344d28ac7ee81f6717f28')))throw Error('Evidence unavailable');
  await page.setViewportSize({width:390,height:844});
  await page.reload();
  if(await page.evaluate(()=>document.documentElement.scrollWidth>window.innerWidth))throw Error('Mobile overflow');
  await page.screenshot({path:path.join(run, 'exceptions-mobile.png')});
  fs.writeFileSync(path.join(run, 'report-check.json'),JSON.stringify({status:'pass',cards:2,menuChoices:true,evidenceCollapsed:true,expandDetails:true,mobileOverflow:false},null,2));
  console.log('PASS: menu/extractor cards, choices, collapsible evidence, desktop/mobile layout.');
 }finally{await browser.close()}
})().catch(error=>{console.error(error);process.exitCode=1});
