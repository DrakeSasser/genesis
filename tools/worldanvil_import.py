"""World Anvil JSON export -> markdown entries (SPEC.md section 12).
usage: python3 wa_import.py <export folder> <output folder>
Everything is imported as visibility: dm. Text is never rewritten, only its markup."""
import json,glob,sys,re,os,base64
SRC,OUT=sys.argv[1:3]
TYPE={'Person':'person','Landmark':'place','Location':'place','Settlement':'place','Item':'item','Spell':'homebrew',
      'Species':'species','Rank':'term','MilitaryConflict':'plot','Technology':'plot','Organization':'faction'}
PREFIX={'Feat:':'feat','Metamagic:':'metamagic','Warlock:':'subclass'}   # articles that World Anvil has no type for
kind_of=lambda t: next((k for p,k in PREFIX.items() if t.startswith(p)),None)
FIELDS=['eyes','hair','skin','height','weight','gender','level','school','castingtime','spellrange','duration','material','type']
REN={'castingtime':'casting_time','spellrange':'range','material':'components','type':'register'}
arts=[json.load(open(f,encoding='utf-8')) for f in sorted(glob.glob(SRC+'/articles/*.json'))]
byid={a['id']:a['title'] for a in arts}; names={a['title'] for a in arts}
stats=dict(links=0,relinked=0,images=0,todo=0,dm=0,hook=0)
fn=lambda t: re.sub(r'\s+',' ',re.sub(r'[^\w\s-]',' ',t)).strip().replace(' ','-').lower()
def conv(a):
    c=a['content'] or ''; imgs=[]
    def im(m):
        s=m[1]
        if s.startswith('data:'):
            ext=re.match(r'data:image/(\w+)',s)[1]; n=fn(a['title'])+'.'+ext
            os.makedirs(OUT+'/images',exist_ok=True); open(f'{OUT}/images/{n}','wb').write(base64.b64decode(s.split(',',1)[1].split('|')[0]+'=='))
        else: n='worldanvil-'+s.split('|')[0]
        stats['images']+=1; imgs.append(n); return f'![[{n}]]'
    c=re.sub(r'\[img:([^\]]*)\]',im,c)
    def ln(m):
        d,i=m[1].strip(),m[2]; t=byid.get(i)
        if not t and d in names: t=d; stats['relinked']+=1
        stats['links']+=1; return f'[[{t}]]' if t==d else (f'[[{t}|{d}]]' if t else f'[[{d}]]')
    c=re.sub(r'@\[([^\]]*)\]\(\w+:([0-9a-f-]+)\)',ln,c)
    c=re.sub(r'\[(\w+)\|[0-9a-f-]{36}\]',r'[\1]',c)
    # his colour code: amber = placeholder, green = possible plot, red = secret
    def amber(m):
        t=m[1].strip(' []'); lead=' ' if m[1].startswith(' ') else ''; stats['todo']+=1; return f'{lead}{{todo: {t}}}'
    c=re.sub(r'\[color:#cfcfcf\|#b58b00\](.*?)\[/color\]',amber,c,flags=re.S)
    c=re.sub(r'\[b\]\[color:#6b8b87\](.*?)\[/color\]\[/b\]',r'«H»[b]\1[/b]',c,flags=re.S)
    c=re.sub(r'\[b\]\[color:#ec4040\](.*?)\[/color\]\[/b\]',r'«D»[b]\1[/b]',c,flags=re.S)
    c=re.sub(r'\[/?color[^\]]*\]','',c)
    c=re.sub(r'\[ol\](.*?)\[/ol\]',lambda m:'\n\n'+'\n'.join(f'{n}. {l[2:].strip()}' for n,l in enumerate([l for l in m[1].split('\n') if l.startswith('- ')],1))+'\n\n',c,flags=re.S)
    c=re.sub(r'\[/?ul\]','\n',c)
    c=c.replace('[br]','\n\n').replace('[p]','').replace('[/p]','\n')
    c=re.sub(r'\[h1\](.*?)\[/h1\]',lambda m:'\n# '+re.sub(r'\[/?[biu]\]','',m[1]).strip()+'\n',c,flags=re.S)
    c=re.sub(r'\[/?u\]','',c)
    for t,s in (('b','**'),('i','*')):
        c=re.sub(rf'\[{t}\](\s*)(.*?)(\s*)\[/{t}\]',lambda m:m[1]+(s+m[2]+s if m[2] else '')+m[3],c,flags=re.S)
    c=re.sub(r'(?m)^TODO:?\s*(.*)$',lambda m:(stats.__setitem__('todo',stats['todo']+1),'{todo: '+m[1].strip()+'}')[1],c)
    out=[]
    for p in re.split(r'(?=«[HD]»)',c):
        if p.startswith('«'):
            k={'H':'hook','D':'dm'}[p[1]]; stats[k]+=1; out.append(f'\n:::{k}\n{p[3:].strip()}\n:::\n')
        else: out.append(p)
    c=''.join(out); c='\n'.join(l.strip() if not l.startswith(' ') else l.strip() for l in c.split('\n'))
    return re.sub(r'\n{3,}','\n\n',c).strip()+'\n',imgs
q=lambda v: json.dumps(v,ensure_ascii=False)
for a in arts:
    t=a['title']; ty='homebrew' if kind_of(t) else TYPE.get(a['entityClass'],'overview'); body,imgs=conv(a)
    fm=[('name',t),('type',ty)]
    if kind_of(t): fm.append(('kind',kind_of(t)))
    fm.append(('visibility','dm'))
    tags=[x.strip() for x in (a.get('tags') or '').split(',') if x.strip()]
    if tags: fm.append(('tags',tags))
    for f in FIELDS:
        v=a.get(f)
        if isinstance(v,str) and v.strip(): fm.append((REN.get(f,f),' '.join(re.sub(r'\[/?p\]',' ',v).split())))
    if isinstance(a.get('species'),dict): fm.append(('species','[['+a['species']['title']+']]'))
    if imgs: fm.append(('images',imgs))
    fm+=[('wa_folder',(a.get('category') or {}).get('title')),('wa_id',a['id'])]
    d=f'{OUT}/{ty}'; os.makedirs(d,exist_ok=True)
    open(f'{d}/{fn(t)}.md','w',encoding='utf-8').write('---\n'+''.join(f'{k}: {q(v)}\n' for k,v in fm)+'---\n\n'+body)
print(len(arts),'entries',stats)
