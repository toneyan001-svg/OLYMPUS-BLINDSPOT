// Maintainer utility. Ordinary Windows builds use the committed multi-size ICO.
// To regenerate in a disposable checkout, install @resvg/resvg-js@2.6.2 and
// png-to-ico@3.0.1 and run node packaging/icon.mjs.
import {readFileSync,writeFileSync} from 'node:fs';
import {Resvg} from '@resvg/resvg-js';
import pngToIco from 'png-to-ico';

const svg=readFileSync(new URL('../ui/mark.svg',import.meta.url));
const frames=[16,20,24,32,40,48,64,96,128,256].map(width=>
  new Resvg(svg,{fitTo:{mode:'width',value:width}}).render().asPng()
);
writeFileSync(new URL('../ui/mark.ico',import.meta.url),await pngToIco(frames));
