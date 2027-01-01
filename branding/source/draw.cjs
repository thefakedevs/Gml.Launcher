'use strict'
// SvoCraft · Срез. Единственный источник контуров. Запуск из архива: node source/draw.cjs
const fs=require('node:fs'),path=require('node:path')
const root=path.join(__dirname,'..')
const paint={night:'#101A21', snow:'#ECEFE9', accent:'#F7A41D'}
const letters=[
  {id:'S', w:96, gap:8, d:'M48 0H16L0 16V44L16 60H72V72H16L0 96H80L96 80V52L80 36H24V24H48Z'},
  {id:'V', w:80, gap:4, d:'M0 0H24L40 64L56 0H80L56 96H24Z'},
  {id:'O', w:76, gap:10,d:'M16 0H60L76 16V80L60 96H16L0 80V16Z M24 24V72H52V24Z'},
  {id:'C', w:68, gap:10,d:'M16 0H68V24H24V72H68V96H16L0 80V16Z'},
  {id:'R', w:76, gap:6, d:'M0 0H56L72 16V50L56 66L76 96H48L28 66H24V96H0Z M24 24V42H48V24Z'},
  {id:'A', w:84, gap:6, d:'M0 96L24 0H60L84 96H60L56 80H28L24 96Z M42 24L34 56H50Z'},
  {id:'F', w:68, gap:8, d:'M0 0H68V24H24V36H60V60H24V96H0Z'},
  {id:'T', w:72, gap:0, d:'M0 0H72V24H48V96H24V24H0Z'}
]
let width=0
for(const letter of letters){letter.x=width;width+=letter.w+letter.gap}
const H=96,T=24
// Цветные части метки не перекрывают друг друга. Отрицательные пространства прозрачны.
const tile=[
  ['wing-left','M0 0H20L4 24H0Z'],
  ['slash','M24 0H32L16 24H8Z'],
  ['wing-right','M36 0H40V24H20Z']
]
function outline(id,d,fill){return '<path id="'+id+'" fill="'+fill+'" fill-rule="evenodd" d="'+d+'"/>'}
function marker(fg,accent,scale=1){
  return tile.map(([id,d])=>outline(id,d.replace(/\d+/g,n=>String(Number(n)*scale)),id==='slash'?accent:fg)).join('\n')
}
function glyph(i,fg,accent){
  const g=letters[i]
  return '<g id="letter-'+g.id+'"'+(g.x?' transform="translate('+g.x+' 0)"':'')+'>\n'+
    outline(g.id+'-outline',g.d,fg)+(i?'':'\n<g id="ally" transform="translate(56 0)">\n'+marker(fg,accent)+'\n</g>')+'\n</g>'
}
const symbol=(fg=paint.snow,accent=paint.accent)=>glyph(0,fg,accent)
const name=(fg=paint.snow,accent=paint.accent)=>letters.map((l,i)=>glyph(i,fg,accent)).join('\n')
const svg=(body,vb,w,h,title)=>'<svg xmlns="http://www.w3.org/2000/svg" width="'+w+'" height="'+h+'" viewBox="'+vb+'" role="img" aria-label="'+title+'">\n<title>'+title+'</title>\n'+body+'\n</svg>\n'
const write=(file,content)=>{const p=path.join(root,file);fs.mkdirSync(path.dirname(p),{recursive:true});fs.writeFileSync(p,content)}
const variants=[
  ['on-dark',paint.snow,paint.accent],['on-light',paint.night,paint.accent],
  ['white','#FFFFFF','#FFFFFF'],['black','#000000','#000000']
]
const background=(p,r)=>'<rect id="background" x="'+(-p)+'" y="'+(-p)+'" width="'+(H+2*p)+'" height="'+(H+2*p)+'" rx="'+r+'" fill="'+paint.night+'"/>'
const square=(p,r,n)=>svg(background(p,r)+'\n'+symbol(),[-p,-p,H+2*p,H+2*p].join(' '),n,n,'SvoCraft')
function build(){
  for (const [variant,fg,accent] of variants) {
    write('logo/SvoCraft-'+variant+'.svg',svg(name(fg,accent),'0 0 '+width+' '+H,width,H,'SvoCraft'))
    write('symbol/S-'+variant+'.svg',svg(symbol(fg,accent),'0 0 96 96',96,96,'SvoCraft'))
  }
  for(const [variant,fg,accent] of variants.slice(0,2)){
    write('marker/Ally-'+variant+'.svg',svg(marker(fg,accent,4),'0 0 160 96',160,96,'SvoCraft · Свой'))
  }
  write('icons/SvoLauncher.svg',square(16,22,512))
  write('icons/favicon.svg',square(16,22,32))
  write('icons/avatar.svg',square(30,0,1024))
  write('icons/square.svg',square(16,0,512))
}
if(require.main===module)build()
module.exports={H,T,width,paint,letters,tile,marker,name,symbol,svg,glyph,square,build}
