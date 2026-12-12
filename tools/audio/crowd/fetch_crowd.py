import sys,re,urllib.request,html,json,os,datetime
out=sys.argv[1]; items=sys.argv[2:]
os.makedirs(out,exist_ok=True)
H={"User-Agent":"Mozilla/5.0"}
def get(u): return urllib.request.urlopen(urllib.request.Request(u,headers=H),timeout=60).read()
meta={}
for it in items:
    user,sid=it.split(":")
    page=get(f"https://freesound.org/people/{user}/sounds/{sid}/").decode("utf8","replace")
    t=re.search(r'og:audio:title" content="([^"]*)"',page); lic=re.search(r'license text" href="([^"]+)"',page)
    m=re.search(r'og:audio" content="https://freesound.orghttps://([^"]*)"',page)
    lt=re.search(r'(Creative Commons 0|Attribution[^<]{0,30}|Public Domain[^<]{0,20})',page)
    desc=re.search(r'og:description" content="([^"]*)"',page)
    mp3="https://"+m.group(1)
    hq=mp3.replace("-lq.mp3","-hq.mp3")
    try: data=get(hq); q="hq"
    except Exception: data=get(mp3); q="lq"
    open(os.path.join(out,f"{sid}.mp3"),"wb").write(data)
    meta[sid]=dict(user=user,page=f"https://freesound.org/people/{user}/sounds/{sid}/",title=html.unescape(t.group(1)) if t else "",license_url=lic.group(1) if lic else "",license_label=lt.group(1) if lt else "",preview=q,preview_url=hq if q=="hq" else mp3,desc=html.unescape(desc.group(1))[:300] if desc else "",retrieved=datetime.date.today().isoformat(),bytes=len(data))
    print(sid,user,q,len(data),meta[sid]["license_url"][-22:],meta[sid]["license_label"])
json.dump(meta,open(os.path.join(out,"_meta.json"),"w"),indent=1)
