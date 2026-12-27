import json,re,urllib.request,urllib.parse,time,sys,io,base64,subprocess
sys.stdout.reconfigure(encoding='utf-8')
UA={'User-Agent':'ArtWallpaper/1.5 (https://github.com/apoplous/art-wallpaper)'}
def raw(u):
    for i in range(4):
        try: return urllib.request.urlopen(urllib.request.Request(u,headers=UA),timeout=40).read()
        except Exception as e: err=e; time.sleep(8*(i+1))
    raise err
c=open('src/Core.cs',encoding='utf-8').read()
dutch=c[c.index('Dutch = new'):c.index('// Greek painters')]
for block in re.findall(r'A\("([^"]+)"\)',dutch):
    for who in block.split('|'):
        try:
            n=json.loads(raw('https://data.rijksmuseum.nl/search/collection?type=painting&imageAvailable=true&creator='+urllib.parse.quote(who)))['partOf']['totalItems']
        except Exception as e: n=str(e)
        print('PROBE R',who,n)
titles=[]
for fam in re.findall(r'"((?:[^"]*\|){6,}[^"]*)",?\s*"((?:[^"]*\|){6,}[^"]*)"\),',c): titles+=fam[1].split('|')
print('PROBE titles',len(titles))
for i in range(0,len(titles),40):
    r=json.loads(raw('https://en.wikipedia.org/w/api.php?action=query&format=json&redirects=1&prop=pageimages&piprop=name&pilimit=50&pilicense=free&titles='+urllib.parse.quote('|'.join(titles[i:i+40]))))
    for p in r['query']['pages'].values():
        if 'pageimage' not in p: print('PROBE NOIMG',p['title'])
    time.sleep(5)
from PIL import Image, ImageDraw
g=c[c.index('string[] Greek = {'):c.index('public static readonly Period[]')]
files=[json.loads('"'+m+'"').split('|')[0] for m in re.findall(r'^\s*"((?:[^"\\]|\\.)*)",$',g,re.M)]
sheet=Image.new('RGB',(1200,200*((len(files)+5)//6)),'white'); d=ImageDraw.Draw(sheet)
for n,f in enumerate(files):
    try:
        r=json.loads(raw('https://commons.wikimedia.org/w/api.php?'+urllib.parse.urlencode({'action':'query','format':'json','prop':'imageinfo','iiprop':'url|extmetadata','iiurlwidth':330,'iiextmetadatafilter':'LicenseShortName','titles':'File:'+f})))
        ii=list(r['query']['pages'].values())[0]['imageinfo'][0]
        lic=ii['extmetadata']['LicenseShortName']['value']
        if lic!='Public domain': print('PROBE LIC',n,f,lic)
        im=Image.open(io.BytesIO(raw(ii['thumburl']))).convert('RGB'); im.thumbnail((196,196))
        x,y=n%6*200,n//6*200; sheet.paste(im,(x+2,y+2)); d.rectangle([x,y,x+22,y+14],fill='black'); d.text((x+4,y+2),str(n),fill='white')
    except Exception as e: print('PROBE MISSING',n,f,e)
    time.sleep(2)
b=io.BytesIO(); sheet.save(b,'JPEG',quality=60); s=base64.b64encode(b.getvalue()).decode()
for i in range(0,len(s),3000): print('PROBE IMG',s[i:i+3000])
