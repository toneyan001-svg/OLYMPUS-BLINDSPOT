"""Offline replay load test. Use --cycles 61 --interval 30 for a half-hour sample.

The WebView bridge is simulated. This measures the UI in an isolated Chromium
process, not TLS or native DPAPI performance. All input is generated locally.
"""
import argparse
import math
import os
from pathlib import Path
import time
from playwright.sync_api import sync_playwright

viewer = (Path(__file__).resolve().parents[1] / 'build/app/Viewer.html').resolve()
parser = argparse.ArgumentParser()
parser.add_argument('--cycles', type=int, default=8)
parser.add_argument('--interval', type=float, default=0)
args = parser.parse_args()
if args.cycles < 7 or not 0 <= args.interval <= 300:
    parser.error('Use at least 7 cycles and a nonnegative interval of at most 300 seconds')

bridge = """
window.chrome=window.chrome||{};
window.chrome.webview={
    addEventListener:(kind,fn)=>window.deliver=data=>fn({data}),
    postMessage:msg=>{
        if(msg.startsWith('receipt:'))window.receipt=msg;
        if(msg.startsWith('reject:')||msg==='team:invalid')throw Error('Synthetic batch rejected');
    }
};
"""
burst = """
({cycle,simulated})=>{
    const check=(ok,name)=>{if(!ok)throw Error(name+' on cycle '+cycle);};
    if(cycle===0){
        window.simDevices=Array.from({length:10},(_,i)=>({label:'SYNTH-'+i,last:''}));
        window.simOrigin=Date.now()-3600000;
        window.simTeam={type:'team',keep:true,devices:simDevices,address:'192.168.0.10',ips:['192.168.0.10'],pin:'AB'.repeat(32)};
        deliver(simTeam);
    }
    const base=Model.demo(), end=3200+cycle*100;
    const frame=(device,index)=>{
        // One agent pauses for four scans. Its resumed queue covers the gap.
        const count=cycle===0?3200:index===9&&cycle===5?650:250;
        const rows=Array.from({length:count},(_,i)=>{
            const n=end-count+i;
            return {...base.rows[48],time:new Date(simOrigin+n*10+index).toISOString(),
                host:device.label,account:'LAB/synthetic',detail:'Test/Թեստ/пример.exe',record:String(n)};
        });
        return {receipt:'r'+cycle+'-'+index,snapshot:{host:device.label,
            checks:[...base.hosts[0].checks,{...base.hosts[0].checks[3],channel:'Microsoft-Windows-Sysmon/Operational'}],
            at:new Date().toISOString(),rows}};
    };
    const devices=cycle>=1&&cycle<=4?simDevices.slice(0,9):simDevices;
    const frames=devices.map(frame);
    const start=performance.now();
    window.receipt='';
    deliver({type:'remote',batch:frames});
    const elapsed=performance.now()-start;
    const header='receipt:'+frames.map(f=>f.receipt).join(',')+':';
    check(receipt.startsWith(header),'incorrect receipt list');
    const saved=JSON.parse(receipt.slice(header.length));
    check(saved.hosts.length===10,'host count');
    const expected=Math.min(35000,32000+cycle*(cycle<=4?900:1000));
    check(saved.rows.length===expected,'retained count');
    const ids=new Set(saved.rows.map(r=>r.host+':'+r.record));
    check(ids.size===expected,'duplicates');
    if(cycle>=5){
        check(saved.gap&&saved.hosts.every(h=>h.rowLimitAt&&!h.byteLimitAt),'retention markers');
        for(const d of simDevices){
            check(ids.has(d.label+':'+(end-3500))&&ids.has(d.label+':'+(end-1)),'resume or cutoff');
            check(!ids.has(d.label+':'+(end-3501)),'retention boundary');
        }
    }
    if(simulated&&cycle===4)simDevices[9].last=new Date(Date.now()-96000).toISOString();
    for(const d of devices)d.last=new Date().toISOString();
    deliver(simTeam);
    if(cycle===4)check(agentStatus(simDevices[9])==='stale','missed stale transition');
    if(cycle>=5)check(simDevices.every(d=>agentStatus(d)==='online'),'missing recovery');
    if(cycle>0&&cycle%6===0){
        sessions.local=empty();
        deliver({type:'restore',payload:receipt.slice(header.length)});
        check(sessions.local.rows.length===expected&&sessions.local.hosts.every(Model.hasLoss),'restore');
    }
    const answer={ms:Math.round(elapsed),retained:saved.rows.length};
    window.receipt='';
    return answer;
}
"""

with sync_playwright() as p:
    browser = p.chromium.launch(executable_path=os.getenv('CHROMIUM'))
    page = browser.new_page(viewport={'width': 1280, 'height': 800})
    errors = []
    page.on('pageerror', lambda error: errors.append(str(error)))
    page.on('request', lambda request: errors.append('unexpected network access')
            if request.url.startswith(('http:', 'https:')) else None)
    page.add_init_script(bridge)
    page.goto(viewer.as_uri())
    diagnostics = page.context.new_cdp_session(page)
    timings = []
    start = time.monotonic()
    for cycle in range(args.cycles):
        due = start + cycle * args.interval
        if due > time.monotonic():
            time.sleep(max(0, due - time.monotonic()))
        result = page.evaluate(burst, {'cycle': cycle, 'simulated': args.interval < 25})
        assert not errors, errors
        timings.append(result['ms'])
        if cycle % 6 == 0 or cycle in (4,5,args.cycles-1):
            # Compare retained heap after collection, separately from timed UI work.
            diagnostics.send('HeapProfiler.collectGarbage')
            used = diagnostics.send('Runtime.getHeapUsage')['usedSize']
            print(f'cycle={cycle} rows={result["retained"]} merge_ms={result["ms"]} '
                  f'js_heap_MiB={used/1048576:.1f}', flush=True)
    browser.close()
    p95 = sorted(timings)[math.ceil(0.95*len(timings))-1]
    print(f'PASS cycles={len(timings)} duration_s={time.monotonic()-start:.1f} '
          f'p95_ms={p95} max_ms={max(timings)}', flush=True)
