const fs = require('node:fs');
const {chromium} = require(require.resolve('playwright', {
  paths: [__dirname, require('node:path').join(require('node:os').homedir(),
    '.cache', 'codex-runtimes', 'codex-primary-runtime', 'dependencies', 'node')]
}));
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const repo = path.resolve(__dirname, '../..');
const run = path.join(repo, 'development/gh2-validation/scratch/run-after-reset-20261202');
fs.mkdirSync(run, {recursive:true});
(async () => {
  const browser = await chromium.launch({executablePath:'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',headless:true});
  try {
    const page = await browser.newPage({viewport:{width:1440,height:1000}});
    await page.goto(pathToFileURL(path.join(repo, 'docs/Nuclei_Component_Guide.html')).href);
    await page.screenshot({path:path.join(run, 'report-desktop.png'),fullPage:true});
    await page.screenshot({path:path.join(run, 'report-overview.png')});
    if (await page.locator('.component').count() !== 41) throw Error('Expected 41 visible component cards');
    await page.getByRole('searchbox').fill('Solver GPU');
    if (await page.locator('.component:visible').count() !== 1) throw Error('Search did not isolate solver');
    await page.locator('.component:visible summary').click();
    const inputs=await page.locator('.component:visible .ports > div:first-child li b').allTextContents();
    if (inputs.join('|')!=='Reset|Run|Voxels|Particles|Solver Settings') throw Error('Report port order incorrect');
    await page.getByRole('searchbox').fill('');
    await page.getByRole('button',{name:'Solver',exact:true}).click();
    if (await page.locator('.component:visible').count() !== 2) throw Error('Category filter incorrect');
    await page.getByRole('button',{name:'All components',exact:true}).click();
    await page.setViewportSize({width:390,height:844});
    await page.goto(pathToFileURL(path.join(repo, 'docs/Nuclei_Component_Guide.html')).href);
    await page.screenshot({path:path.join(run, 'report-mobile.png'),fullPage:true});
    await page.screenshot({path:path.join(run, 'report-mobile-top.png')});
    const overflow=await page.evaluate(()=>document.documentElement.scrollWidth>window.innerWidth);
    if(overflow) throw Error('Mobile horizontal overflow');
    const broken=await page.locator('img').evaluateAll(imgs=>imgs.filter(i=>!i.complete||!i.naturalWidth).map(i=>i.src));
    if(broken.length) throw Error('Broken images: '+broken.join(','));
    fs.writeFileSync(path.join(run, 'report-check.json'),JSON.stringify({status:'pass',cards:41,search:true,categoryFilter:true,solverInputOrder:inputs,mobileOverflow:false,brokenImages:0},null,2));
    console.log('PASS: 41 cards; search, filters, input order, desktop/mobile layout and images.');
  } finally {await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
