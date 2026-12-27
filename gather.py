import json,re,urllib.request,urllib.parse,time,sys,io,base64,gzip
from PIL import Image, ImageDraw
sys.stdout.reconfigure(encoding='utf-8')
UA={'User-Agent':'ArtWallpaper/1.6 (https://github.com/apoplous/art-wallpaper)'}
def raw(u,h={}):
    for i in range(5):
        try: return urllib.request.urlopen(urllib.request.Request(u,headers=dict(UA,**h)),timeout=90).read()
        except Exception as e: err=e; time.sleep(10*(i+1))
    raise err
def sparql(q): return json.loads(raw('https://query.wikidata.org/sparql?format=json&query='+urllib.parse.quote(q)))['results']['bindings']
def blob(tag,b):
    s=base64.b64encode(b).decode()
    for i in range(0,len(s),3000): print(tag,s[i:i+3000])
# famous paintings: on Wikipedia in many languages, painter dead for over 70 years
rows=sparql('''SELECT ?title ?n (SAMPLE(?al) AS ?artist) (MIN(YEAR(?i)) AS ?year) WHERE {
 ?p wdt:P31 wd:Q3305213; wikibase:sitelinks ?n. FILTER(?n>=6)
 ?art schema:about ?p; schema:isPartOf <https://en.wikipedia.org/>; schema:name ?title.
 ?p wdt:P170 ?a. ?a wdt:P570 ?d. FILTER(YEAR(?d)<1956) ?a rdfs:label ?al. FILTER(LANG(?al)="en")
 OPTIONAL{?p wdt:P571 ?i} } GROUP BY ?title ?n ORDER BY DESC(?n)''')
famous={}
for r in rows:
    t=r['title']['value']; famous.setdefault(t,(t,r['artist']['value'],r.get('year',{}).get('value','')))
titles=list(famous); ok=set()
for i in range(0,len(titles),50):
    q={'action':'query','format':'json','prop':'pageimages','piprop':'thumbnail|name','pithumbsize':960,'pilimit':50,'pilicense':'free','titles':'|'.join(titles[i:i+50])}
    r=json.loads(raw('https://en.wikipedia.org/w/api.php?'+urllib.parse.urlencode(q)))
    for p in r['query']['pages'].values():
        th=p.get('thumbnail')
        if th and p['title'] in famous and not p['pageimage'].lower().endswith('.svg'): ok.add(p['title'])
    time.sleep(1)
out=[famous[t] for t in titles if t in ok]
print('STAT famous',len(rows),len(out))
blob('FAM',gzip.compress(json.dumps(out,ensure_ascii=False).encode()))
# Greek painters
files={}
def commons(q):
    u='https://commons.wikimedia.org/w/api.php?'+urllib.parse.urlencode({'action':'query','format':'json','generator':'search','gsrsearch':q+' filetype:bitmap','gsrnamespace':6,'gsrlimit':100,'prop':'imageinfo','iiprop':'size|url|extmetadata','iiurlwidth':330,'iiextmetadatafilter':'LicenseShortName'})
    try: r=json.loads(raw(u))
    except Exception as e: print('STAT err',q,e); return
    for p in r.get('query',{}).get('pages',{}).values():
        if not p.get('imageinfo'): continue
        ii=p['imageinfo'][0]; t=p['title'][5:]
        if max(ii['width'],ii['height'])<1400 or ii.get('extmetadata',{}).get('LicenseShortName',{}).get('value')!='Public domain': continue
        if re.search(r'(?i)detail|photo|stamp|grave|bust|statue|signature|\.pdf|\.tif|nude|γυμν',t): continue
        files.setdefault(t,(q,ii.get('thumburl') or ii['url']))
    time.sleep(2)
for q in ['Gyzis','Gysis','Iakovidis','Jakobides','Ιακωβίδης','Γύζης','Volanakis','Βολανάκης','"Nikiforos Lytras"','"Νικηφόρος Λύτρας"','"Nikolaos Lytras"','"Νίκος Λύτρας"','Vryzakis','Βρυζάκης','Pantazis painter','Sabbides','Savvidis painting','Roilos','Lembesis','Λεμπέσης','Altamouras','Αλταμούρας','Maleas','Μαλέας','Parthenis painting -Parthenon','"Theodoros Rallis"','Ralli painter orientalist','Xydias','Vokos','Chatzis painter','Χατζής ζωγράφος','Prosalentis','Kounelakis','Tsokos painting','Iatridis painting','Oikonomou painter Aristeidis','Zacharias painter Greek','Giallinas','Γιαλλινάς','Thomopoulos painting','Θωμόπουλος πίνακας','Mathiopoulos','Ektoras Doukas','Romanidis','Kalogeropoulos painting','Bokatsiambis','Triantafyllidis painting','"Theophilos Hatzimihail"','Θεόφιλος Χατζημιχαήλ','National Gallery Corfu Annex anagoria','National Gallery Athens Greek painting 19th century']:
    commons(q)
for r in sparql('''SELECT ?img ?al WHERE { ?p wdt:P31 wd:Q3305213; wdt:P170 ?a; wdt:P18 ?img. ?a wdt:P27 wd:Q41; wdt:P570 ?d. FILTER(YEAR(?d)<1956) ?a rdfs:label ?al. FILTER(LANG(?al)="en") }'''):
    t=urllib.parse.unquote(r['img']['value'].split('FilePath/')[1]).replace('_',' ')
    if t not in files: commons('"%s"'%t.rsplit('.',1)[0].replace('"','')[:80])
items=list(files.items())
print('STAT greek',len(items))
blob('GRK',gzip.compress(json.dumps([(t,q) for t,(q,_) in items],ensure_ascii=False).encode()))
for page in range(0,len(items),48):
    sheet=Image.new('RGB',(1600,200*6),'white'); d=ImageDraw.Draw(sheet)
    for k,(t,(q,u)) in enumerate(items[page:page+48]):
        try:
            im=Image.open(io.BytesIO(raw(u))).convert('RGB'); im.thumbnail((196,196))
            x,y=k%8*200,k//8*200; sheet.paste(im,(x+2,y+2)); d.rectangle([x,y,x+28,y+14],fill='black'); d.text((x+4,y+2),str(page+k),fill='white')
        except Exception as e: print('STAT thumbfail',page+k,e)
        time.sleep(1)
    b=io.BytesIO(); sheet.save(b,'JPEG',quality=55); blob('SHEET%d'%(page//48),b.getvalue())
