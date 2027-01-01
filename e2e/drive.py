import subprocess as sp, threading, queue, time, re, sys, os, hashlib, base64, xml.etree.ElementTree as ET
bad=0; log=[]; q=queue.Queue()
def adb(*a,**k): return sp.run(['adb',*a],capture_output=True,timeout=60,**k).stdout
def sh(c): return adb('shell',c).decode('utf8','replace')
def ck(n,ok):
    global bad; print(('ok   ' if ok else 'FAIL ')+n,flush=True); bad+=not ok
    if not ok: shot('fail%d'%bad); print('     texts:',[t for t,_ in nodes()][:40]); print('     log:',log[-6:])
os.makedirs('/tmp/inbox',exist_ok=True)
p=sp.Popen(['dotnet','e2e/host/out/t.dll','/tmp/inbox','47611'],stdin=sp.PIPE,stdout=sp.PIPE,text=True,encoding='utf8',bufsize=1)
def rd():
    for l in p.stdout: log.append(l.strip()); q.put(l.strip())
threading.Thread(target=rd,daemon=True).start()
def wait(s,t=8):
    e=time.time()+t
    while time.time()<e:
        try: l=q.get(timeout=.2)
        except queue.Empty: continue
        if l.startswith(s): return l
def ask(c,s): p.stdin.write(c+'\n'); p.stdin.flush(); return wait(s)
def clear():
    while not q.empty(): q.get()
def nodes():
    for _ in range(3):
        sh('uiautomator dump /sdcard/u.xml >/dev/null 2>&1'); x=adb('exec-out','cat','/sdcard/u.xml')
        try: r=ET.fromstring(x); break
        except ET.ParseError: time.sleep(.5)
    else: return []
    o=[]
    for n in r.iter('node'):
        b=list(map(int,re.findall(r'\d+',n.get('bounds')))); c=((b[0]+b[2])//2,(b[1]+b[3])//2)
        for k in('text','content-desc','hint'):
            if n.get(k): o.append((n.get(k),c))
    return o
def find(s,t=8):
    e=time.time()+t
    while True:
        all=nodes()
        for n,c in all:
            if s.lower()==n.lower(): return c
        for n,c in all:
            if s.lower() in n.lower(): return c
        if time.time()>e: return None
def tap(s,t=8):
    c=find(s,t); ck('there is "%s"'%s,c is not None)
    if c: sh('input tap %d %d'%c); time.sleep(.6)
    return c
def shot(n):
    open('/tmp/s.png','wb').write(adb('exec-out','screencap','-p')); sp.run(['convert','/tmp/s.png','-resize','540x','-quality','78','/tmp/s.jpg']); b=base64.b64encode(open('/tmp/s.jpg','rb').read()).decode(); print('IMG '+n)
    for i in range(0,len(b),3000): print('B64 '+b[i:i+3000])
    print('END '+n,flush=True)
ck('host ready',wait('READY',20) is not None)
good=0
for _ in range(60): # the emulator's Wi-Fi comes and goes right after the start
    good=good+1 if 'wlan0' in sh('ip route get 10.0.2.2 2>/dev/null; ip addr show wlan0') and '1 received' in sh('ping -c1 -W1 10.0.2.2') else 0
    if good>=8: break
    time.sleep(1)
print('     network steady:',good)
print('android',sh('getprop ro.build.version.sdk').strip(),sh('wm size').strip())
print(sp.run(['adb','install','-r',sys.argv[1]],capture_output=True,text=True).stdout); A='io.github.modikrish.pilldock'
sh('pm grant %s android.permission.POST_NOTIFICATIONS'%A); sh('settings put global hide_error_dialogs 1; cmd uimode night yes'); time.sleep(8); sh('logcat -c'); sh('am start -W -n %s/.MainActivity'%A); time.sleep(3); shot('pair')
code=ask('begin','CODE')[5:]
tap('Code'); sh('input text '+code[:4].lower()+'%s'+code[4:]); time.sleep(.5); shot('pair-typed'); sh('input keyevent 4'); time.sleep(1)
if sys.argv[2]=='29': tap('Type in the address instead'); sh('input text 10.0.2.2'); time.sleep(.5); shot('pair-address'); sh('input keyevent 4'); time.sleep(1)
clear()
c=[c for n,c in nodes() if n=='Pair']; ck('there is the button to pair',bool(c)); sh('input tap %d %d'%c[-1]); came=wait('CAME',15); ck('paired and connected: %s'%came,came is not None); ck('says so',find('Connected',5) is not None); time.sleep(1); shot('remote'); sh('cmd uimode night no'); time.sleep(2.5); shot('remote-light'); sh('settings put system accelerometer_rotation 0; settings put system user_rotation 1'); time.sleep(3); shot('wide'); sh('settings put system user_rotation 0; cmd uimode night yes'); time.sleep(3); ck('the song is shown',find('Morning Tide') is not None)
pad=find('Touchpad'); clear(); sh('input swipe %d %d %d %d 300'%(pad[0]-150,pad[1],pad[0]+150,pad[1]+60)); time.sleep(1); mv=[tuple(map(int,l.split()[2:])) for l in log if l.startswith('HAND move')]; ck('the pad moves the mouse by %s in %d steps'%((sum(m[0] for m in mv),sum(m[1] for m in mv)),len(mv)),sum(m[0] for m in mv)>50 and not any('button' in l for l in log))
clear(); sh('input tap %d %d'%pad); ck('a tap clicks',wait('HAND button')=='HAND button left True' and wait('HAND button')=='HAND button left False'); time.sleep(.5)
clear(); tap('Right'); ck('right button',wait('HAND button')=='HAND button right True' and wait('HAND button')=='HAND button right False')
clear(); tap('Lock the PC'); ck('lock',wait('HAND do')=='HAND do lock'); clear(); tap('Pause'); ck('play',wait('HAND do')=='HAND do playpause')
clear(); v=find('Volume'); sh('input swipe %d %d %d %d 400'%(v[0],v[1],v[0]-200,v[1])); time.sleep(.6); vs=[int(l.split()[2]) for l in log if l.startswith('HAND volume')]; ck('the volume slider: %s'%vs[-3:],len(vs)>0 and vs[-1]<50)
clear(); tap('Keyboard'); time.sleep(2); tap('Ctrl'); shot('keyboard'); sh('input text c'); k=wait('HAND key'); ck('Ctrl and then c: %s'%k,k=='HAND key c [ctrl]'); sh('input text Hello'); time.sleep(1); t=''.join(l[10:] for l in log if l.startswith('HAND type')); ck('typing: '+t,t=='Hello')
# a key of the on-screen keyboard itself
w,h=map(int,re.findall(r'(\d+)x(\d+)',sh('wm size'))[-1]); clear(); n=len(log)
for y in(.70,.75,.80): sh('input tap %d %d'%(w*.25,h*y)); time.sleep(.4)
print('     on-screen keys gave',[l for l in log[n:] if 'HAND' in l]); ck('the on-screen keyboard types',any(l.startswith(('HAND type','HAND key')) for l in log[n:]))
sh('input keyevent 4'); time.sleep(1.5); clear(); tap('More'); time.sleep(.6); shot('menu'); tap('Show desktop'); ck('desktop',wait('HAND key')=='HAND key d [win]')
# the PC's screen
clear(); tap('Screen of the PC'); ck('the screen is asked for',wait('HAND look',10) is not None); time.sleep(3); shot('screen')
W,H=sorted(map(int,re.findall(r'(\d+)x(\d+)',sh('wm size'))[-1]),reverse=True); clear(); sh('input tap %d %d'%(W//2,H//2)); r=wait('HAND point'); ck('touching it: %s'%r,bool(r) and all(.4<float(x)<.6 for x in r.split()[3:]) and wait('HAND button')=='HAND button left True' and wait('HAND button')=='HAND button left False')
clear(); sh('input swipe %d %d %d %d 300'%(W//2,H*2//3,W//2,H//3)); time.sleep(.8); wh=[int(l.split()[3]) for l in log if l.startswith('HAND wheel')]; ck('moving a finger scrolls: %s'%sum(wh),sum(wh)<-80)
clear(); sh('input swipe %d %d %d %d 900'%(W//2,H//2,W//2,H//2)); r=wait('HAND button'); ck('holding is a right click: %s'%r,r=='HAND button right True')
clear(); tap('Another screen'); r=wait('HAND look',6); ck('another screen: %s'%r,(r or '').startswith('HAND look 1')); tap('Keyboard'); time.sleep(2); shot('screen-keyboard'); clear(); sh('input text hey'); time.sleep(.6); ck('typing there',''.join(l[10:] for l in log if l.startswith('HAND type')).endswith('hey')); sh('input keyevent 4'); time.sleep(1); clear(); sh('input keyevent 4'); ck('back stops it',wait('WATCHED',8) is not None); time.sleep(2)
# settings
clear(); tap('Settings'); time.sleep(1.5); ck('upright again',int(re.findall(r'cur=(\d+)x(\d+)',sh('dumpsys window displays'))[0][0])<int(re.findall(r'cur=(\d+)x(\d+)',sh('dumpsys window displays'))[0][1])); shot('settings'); tap('Dark mode'); ck('a switch',wait('HAND set')=='HAND set dark false'); v=find('Brightness'); c=[c for n,c in nodes() if n=='Brightness']; clear(); sh('input swipe %d %d %d %d 300'%(c[-1][0],c[-1][1],c[-1][0]-250,c[-1][1])); time.sleep(.8); r=[l for l in log if 'set brightness' in l]; ck('a slider: %s'%r[-1:],len(r)>0)
clear(); tap('Power mode'); time.sleep(.5); shot('choice'); tap('Fast'); ck('a choice',wait('HAND set')=='HAND set power 2'); time.sleep(.5); clear(); c=[c for n,c in nodes() if n=='PillDock']; sh('input tap %d %d'%c[0]); time.sleep(1); shot('settings-pilldock'); tap('Magnify'); ck('PillDock too',wait('HAND set')=='HAND set pill.Magnify true'); sh('input keyevent 4'); time.sleep(1)
# this phone on the PC
clear(); tap('More'); tap('Show this phone on the PC'); time.sleep(2); shot('consent')
for _ in range(3):
    c=None
    for b in ('Start now','Share screen','Start recording','Start','Next'):
        c=[c for n,c in nodes() if n.lower()==b.lower()]
        if c: break
    if not c: break
    sh('input tap %d %d'%c[-1]); time.sleep(1.5)
ck('the phone is shown there',wait('MIRROR',10) is not None); time.sleep(2); sh('input keyevent 3'); time.sleep(2); n=len([l for l in log if l.startswith('MIRROR')]); print('     ',[l for l in log if l.startswith('MIRROR')][-3:])
try:
    sp.run(['convert','/tmp/mirror.jpg','-resize','540x','-quality','78','/tmp/s.jpg']); b=base64.b64encode(open('/tmp/s.jpg','rb').read()).decode(); print('IMG mirrored'); [print('B64 '+b[i:i+3000]) for i in range(0,len(b),3000)]; print('END mirrored')
except OSError as e: print(e)
sh('am start -W -n %s/.MainActivity'%A); time.sleep(2); clear(); tap('More'); tap('Stop showing this phone'); ck('and stops',wait('MIRROR closed',6) is not None); time.sleep(2)
# sharing
clear(); sh("am start -W -a android.intent.action.SEND -t text/plain --es android.intent.extra.TEXT 'Look\\ https://example.com/a?b=1' -n %s/.MainActivity"%A); time.sleep(2); shot('share-link'); tap('Open on PC'); ck('a shared link opens there',wait('HAND open')=='HAND open https://example.com/a?b=1')
data=os.urandom(7_000_001); open('/tmp/trip.bin','wb').write(data); adb('push','/tmp/trip.bin','/sdcard/Download/trip.bin'); sh('content call --uri content://media --method scan_file --arg /sdcard/Download/trip.bin'); time.sleep(2)
clear(); tap('Send files'); time.sleep(3); shot('picker')
if not find('trip.bin',3):
    tap('Show roots',3); time.sleep(1); c=[c for n,c in nodes() if n=='Downloads']; c and sh('input tap %d %d'%c[-1]); time.sleep(2)
tap('trip.bin'); r=wait('RECEIVED',30); ck('the PC got it: %s'%r,r is not None and open('/tmp/inbox/trip.bin','rb').read()==data); time.sleep(.3); shot('sent')
back=os.urandom(5_000_001); open('/tmp/from pc.bin','wb').write(back); time.sleep(1); clear(); ask('offer /tmp/from pc.bin','OK'); d=wait('DELIVERED',30); ck('the phone got one: %s'%d,d is not None); got=adb('exec-out','cat "/sdcard/Download/from pc.bin"'); ck('and it is the same (%d)'%len(got),hashlib.md5(got).digest()==hashlib.md5(back).digest()); time.sleep(.5)
clear(); ask('locked','OK'); ck('locked is shown',find('Locked',5) is not None); shot('locked')
clear(); sh('input keyevent 3'); ck('left: hangs up',wait('WENT',30) is not None); ask('offer /tmp/from pc.bin','OK'); time.sleep(2); clear(); sh('am start -W -n %s/.MainActivity'%A); ck('back: connects by itself',wait('CAME',12) is not None); ck('and gets what waited',wait('DELIVERED',20) is not None)
ask('forget','OK'); ck('removed on the PC is shown',find('Removed on the PC',12) is not None); shot('removed'); tap('More'); time.sleep(1); shot('menu'); tap('Forget this PC'); time.sleep(1); tap('Forget this PC'); ck('back at pairing',find('Pair with your PC',5) is not None)
if sys.argv[2]=='29': ck('without Bluetooth there is no choice',not any(n=='Bluetooth' for n,c in nodes()))
else:
    tap('Bluetooth'); time.sleep(1.5); shot('bluetooth-ask')
    if sys.argv[2]!='29': tap('Allow',4); time.sleep(1.5)
    if sys.argv[2]!='29': 
        a=[c for n,c in nodes() if n=='Allow']; a and sh('input tap %d %d'%a[-1]); time.sleep(1.5)
    shot('bluetooth'); print('     bluetooth says',[t for t,_ in nodes()][:12]); ck('bluetooth says what is missing',find('Bluetooth settings',4) is not None); tap('Wi-Fi'); ck('and back to Wi-Fi',find('address instead',5) is not None)
cr=sh('logcat -d -s AndroidRuntime:E StrictMode:E'); ck('no crash','FATAL' not in cr); print(cr[-2500:] if 'FATAL' in cr else '')
for l in log:
    if l.startswith('TROUBLE'): print('    ',l)
print('E2E',('FAILED %d'%bad) if bad else 'ALL PASSED'); p.kill(); sys.exit(bool(bad))
