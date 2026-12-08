import sys, json, csv, collections
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent/'python_deps'))
import numpy as np
sys.path.insert(0,str(Path(__file__).resolve().parents[2]/'tools'))
from study3_trial_reader import strict_rows
sys.stdout.reconfigure(encoding='utf-8')
ROOT=Path(r'D:\2026.7.18PilotStudy\MagicTap2.0与动态阈值对比分析_20261025\原始数据11.15'); OUT=ROOT.parent/'分析结果_20261115'
R=json.loads((OUT/'analysis.json').read_text(encoding='utf-8'));T=strict_rows(OUT/'trial_metrics.csv')
truth=lambda x:str(x).lower() in ('true','1')
replay=[];diag={}
for file in ROOT.rglob('*-common-motion.csv'):
    raw=[r for r in strict_rows(file) if truth(r['experimentStarted'])];mode=raw[0]['mode']
    gates=collections.Counter();thresholds=[]
    for seq in range(1,49):
        cr=[r for r in raw if int(r['case'])==seq]
        selected=[r for r in cr if truth(r['selected'])];assert len(selected)==1
        actual=selected[0]
        # No synthetic future samples: replay is right-censored at actual selection.
        eligible=[r for r in cr if truth(r['inside']) and truth(r['sampleAccepted']) and truth(r['hasAcceleration']) and truth(r['hasVelocity']) and float(r['sampleTimestamp'])<=float(actual['sampleTimestamp'])]
        first={}; hits={}
        for algorithm in ['dynamic','magic2','fixed005']:
            for r in eligible:
                v=float(r['triggerSpeed']);a=float(r['triggerAcceleration']);vp=float(r['previousSpeed'])
                limit=0.05+0.01*np.clip(vp/0.6,0,1) if algorithm=='dynamic' else (0.2 if algorithm=='magic2' else 0.05)
                if v<limit and a<(11.661 if algorithm=='magic2' else 2):first[algorithm]=float(r['sampleTimestamp']);hits[algorithm]=r;break
        observed='dynamic' if mode=='ixdlDynamic' else 'magic2'
        assert abs(first[observed]-float(actual['sampleTimestamp']))<1e-8, (mode,seq,first,actual)
        replay.append({'mode':mode,'trial':seq,'id':int(actual['id']),'eligible_samples':len(eligible),'actual_sample_timestamp_s':float(actual['sampleTimestamp']),
                       **{a+'_first_timestamp_s':first.get(a) for a in ['dynamic','magic2','fixed005']},
                       'magic2_advance_ms':(first[observed]-first['magic2'])*1000,
                       'fixed005_same_sample':first.get('fixed005')==float(actual['sampleTimestamp']),
                       'fixed005_observed_before_end':'fixed005' in first})
        if mode=='ixdlDynamic':
            for r in eligible:
                limit=float(r['speedThreshold']);v=float(r['triggerSpeed']);a=float(r['triggerAcceleration'])
                thresholds.append(limit)
                gates[('speed_pass' if v<limit else 'speed_fail')+'_'+('accel_pass' if a<2 else 'accel_fail')]+=1
    diag[mode]={'inside_preselection_gate_counts':dict(gates),'inside_speed_threshold_min':min(thresholds) if thresholds else None,'inside_speed_threshold_max':max(thresholds) if thresholds else None}
dyn=[r for r in replay if r['mode']=='ixdlDynamic']; mt2=[r for r in replay if r['mode']=='magicTap2']
diag['dynamic_trajectory_replay']={'n':len(dyn),'magic2_strictly_earlier':sum(r['magic2_advance_ms']>1e-5 for r in dyn),'magic2_advance_mean_ms':float(np.mean([r['magic2_advance_ms'] for r in dyn])),'magic2_advance_median_ms':float(np.median([r['magic2_advance_ms'] for r in dyn])),'fixed005_same_sample':sum(r['fixed005_same_sample'] for r in dyn),'fixed005_not_yet_observed_by_actual_end':sum(not r['fixed005_observed_before_end'] for r in dyn)}
diag['magic2_trajectory_replay']={'n':len(mt2),'dynamic_already_qualifies':sum(r['dynamic_first_timestamp_s'] is not None for r in mt2),'dynamic_right_censored':sum(r['dynamic_first_timestamp_s'] is None for r in mt2)}
with (OUT/'same_trajectory_replay.csv').open('w',encoding='utf-8-sig',newline='') as f:
    w=csv.DictWriter(f,fieldnames=list(replay[0]));w.writeheader();w.writerows(replay)
(OUT/'replay_diagnostics.json').write_text(json.dumps(diag,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(diag,ensure_ascii=False,indent=2))
# Verify record-level exceptions, including cross-block reset and cached geometry.
for m in ['ixdlDynamic','magicTap']:
    file=next(p for p in ROOT.rglob('*-attribution-entry-summary.csv') if strict_rows(p)[0]['mode']==m)
    es=strict_rows(file); ev=strict_rows(next(file.parent.glob('*-attribution-events.csv')))
    if m=='ixdlDynamic':
        print('DYNAMIC_BLOCK_BOUNDARY',[{k:r[k] for k in ['trialSequence','case','id','experimentStarted','event','reason','outcome','entrySequence']} for r in es if r['case'] in ('32','33')])
    else:
        issues=[]
        for e in es:
            if not truth(e['experimentStarted']) or e['outcome']!='trigger':continue
            d=json.loads(e['decisionJson'])
            if not d['tipInside'] and d['distalInside']:
                issues.append({'trial':e['trialSequence'],'id':e['id'],'tipInside':d['tipInside'],'distalInside':d['distalInside'],'motionSequence':d['motionSequence']})
        print('MAGIC_DISTAL_ONLY_SNAPSHOTS',issues)
# Scientific descriptive plots, all 48 observations retained per technique.
import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
plt.rcParams.update({'font.family':'Microsoft YaHei','axes.unicode_minus':False,'font.size':11,'axes.spines.top':False,'axes.spines.right':False})
modes=['ixdlDynamic','magicTap2','magicTap'];labels=['动态阈值','Magic Tap 2.0','Magic Tap'];colors=['#3477B8','#D78332','#728272']
fig,axs=plt.subplots(2,2,figsize=(13,9),layout='constrained')
fig.suptitle('11月15日对比：每种技术48次选择',fontsize=19,fontweight='bold')
ax=axs[0,0];rng=np.random.default_rng(1115)
for i,m in enumerate(modes):
    a=np.array([float(t['used_time_s']) for t in T if t['mode']==m])
    ax.scatter(i+rng.uniform(-.13,.13,len(a)),a,s=18,color=colors[i],alpha=.45)
    ax.plot([i-.19,i+.19],[a.mean()]*2,color=colors[i],lw=4,label=labels[i]);ax.text(i,a.mean()+.12,f'{a.mean():.3f}',ha='center',fontweight='bold')
ax.set(xticks=range(3),xticklabels=labels,ylabel='任务总耗时（秒）',title='每个点是一项试次；横线为均值',ylim=(0,4.4));ax.grid(axis='y',alpha=.15)
ax=axs[0,1];x=np.arange(3);w=.32
a=[R[m]['overall']['final_entry_trigger_s']['mean']*1000 for m in modes];b=[R[m]['overall']['first_entry_to_trigger_s']['mean']*1000 for m in modes]
p=ax.bar(x-w/2,a,w,color='#8CAEC7',label='最后一次进入 → 触发');q=ax.bar(x+w/2,b,w,color='#305B7B',label='首次进入 → 最终触发（含重入）')
ax.bar_label(p,fmt='%.0f',padding=3);ax.bar_label(q,fmt='%.0f',padding=3)
ax.set(xticks=x,xticklabels=labels,ylabel='平均耗时（毫秒）',title='进入后的等待：两种计时口径',ylim=(0,470));ax.legend(frameon=False,fontsize=9,loc='upper left');ax.grid(axis='y',alpha=.15)
ax=axs[1,0]
for i,m in enumerate(modes):
    values=[R[m]['by_id'][str(k)]['used_time_s']['mean'] for k in (1,2,3)]
    p=ax.bar(x+(i-1)*.24,values,.24,color=colors[i],label=labels[i]);ax.bar_label(p,fmt='%.2f',padding=3,fontsize=9)
ax.set(xticks=x,xticklabels=['ID 1：直径9 cm','ID 2：直径6 cm','ID 3：直径3 cm'],ylabel='任务平均总耗时（秒）',title='按难度分层：每个条件16次',ylim=(0,1.9));ax.legend(frameon=False,fontsize=9,loc='upper left');ax.grid(axis='y',alpha=.15)
ax=axs[1,1]
for i,m in enumerate(modes):
    values=[R[m]['by_id'][str(k)]['first_entry_successes']/16*100 for k in (1,2,3)]
    p=ax.bar(x+(i-1)*.24,values,.24,color=colors[i]);ax.bar_label(p,labels=[f'{int(v*16/100)}/16' for v in values],padding=3,fontsize=9)
ax.set(xticks=x,xticklabels=['ID 1：直径9 cm','ID 2：直径6 cm','ID 3：直径3 cm'],ylabel='首次进入即成功（%）',title='动态阈值的小目标表现需重点检查',ylim=(0,115));ax.grid(axis='y',alpha=.15)
fig.supxlabel('一组固定顺序会话的描述结果。接触区域与视觉反馈未完全统一；不代表群体统计结论。',fontsize=10)
fig.savefig(OUT/'comparison_overview.png',dpi=160);plt.close(fig)
