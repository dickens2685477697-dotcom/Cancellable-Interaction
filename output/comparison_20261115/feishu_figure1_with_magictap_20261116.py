import os,sys,json,csv
from pathlib import Path
HERE=Path(__file__).parent
sys.path.insert(0,str(HERE/'python_deps'));os.environ['MPLCONFIGDIR']=str(HERE/'mpl_cache')
import numpy as np
import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
OUT=Path(r'D:\2026.7.18PilotStudy\MagicTap2.0与动态阈值对比分析_20261025\分析结果_20261115')
R=json.loads((OUT/'analysis.json').read_text(encoding='utf-8'))
with (OUT/'trial_metrics.csv').open(encoding='utf-8-sig') as f:T=list(csv.DictReader(f))
with (OUT/'same_trajectory_replay.csv').open(encoding='utf-8-sig') as f:P=list(csv.DictReader(f))
modes=['magicTap2','ixdlDynamic','magicTap']; labels=['Magic Tap 2.0','动态阈值','原版 Magic Tap'];colors=['#BF8B54','#5789B1','#708B78']

raw = Path(r"D:\2026.7.18PilotStudy\MagicTap2.0与动态阈值对比分析_20261025\原始数据11.15\Magictap\20261115-21-13-44\20261115-21-13-44-attribution-entry-summary.csv")
with raw.open(encoding="utf-8-sig", newline="") as f:
    entries = list(csv.DictReader(f))
entries = [r for r in entries if r["experimentStarted"] == "1" and r["outcome"] == "trigger"]
assert len(entries) == 48 and len({int(r["trialSequence"]) for r in entries}) == 48
assert {int(r["trialSequence"]) for r in entries} == set(range(1, 49))
original_speeds = np.array([json.loads(r["decisionJson"])["indexSpeed"] for r in entries], dtype=float)
assert np.isfinite(original_speeds).all() and (original_speeds >= 0).all()
assert all(r["reason"] == "legacy_complete_selection" and r["observationBasis"] == "cached_legacy_callbacks" for r in entries)
print("Magic Tap event speeds:", len(original_speeds), "mean", original_speeds.mean(), "median", np.median(original_speeds), "min", original_speeds.min(), "max", original_speeds.max())
plt.rcParams.update({'font.family':'Microsoft YaHei','font.size':11,'axes.unicode_minus':False,'axes.spines.top':False,'axes.spines.right':False})
rng=np.random.default_rng(1115)
def box(ax,k,scale=1,only=None):
    chosen=only or modes
    for i,m in enumerate(chosen):
        a=np.array([float(t[k])*scale for t in T if t['mode']==m and t[k]!=''])
        c=colors[modes.index(m)]
        ax.boxplot([a],positions=[i],widths=.5,patch_artist=True,showfliers=False,showmeans=True,
                   boxprops={'facecolor':c,'alpha':.18,'edgecolor':c},medianprops={'color':'#222','linewidth':1.5},
                   whiskerprops={'color':c},capprops={'color':c},meanprops={'marker':'D','markerfacecolor':'white','markeredgecolor':'#222','markersize':5})
        ax.scatter(i+rng.uniform(-.15,.15,len(a)),a,color=c,s=16,alpha=.7,edgecolors='none',zorder=3)
    ax.set_xticks(range(len(chosen)),[labels[modes.index(m)] for m in chosen]);ax.grid(axis='y',alpha=.15);ax.set_ylim(bottom=0)
fig,axes=plt.subplots(2,2,figsize=(12,9),layout='constrained');fig.suptitle('图1  正常选择：触发运动学与等待分布',fontsize=18,fontweight='bold')
box(axes[0,0],'trigger_speed',only=modes[:2]); ax = axes[0,0]; c = colors[2]
ax.boxplot([original_speeds], positions=[2], widths=.5, patch_artist=True, showfliers=False, showmeans=True,
           boxprops={'facecolor':c,'alpha':.18,'edgecolor':c}, medianprops={'color':'#222','linewidth':1.5},
           whiskerprops={'color':c}, capprops={'color':c}, meanprops={'marker':'D','markerfacecolor':'white','markeredgecolor':'#222','markersize':5})
ax.scatter(2+np.random.default_rng(1116).uniform(-.15,.15,len(original_speeds)),original_speeds,color=c,s=16,alpha=.7,edgecolors='none',zorder=3)
ax.set_xticks([0,1,2],['Magic Tap 2.0\n判定样本','动态阈值\n判定样本','原版 Magic Tap\n触发时快照'])
ax.axhline(.2,color=colors[0],ls='--',lw=1);ax.axhspan(.05,.06,color=colors[1],alpha=.15)
ax.set(title='触发时食指速度',ylabel='速度（m/s）',ylim=(0,.32));ax.text(.03,.95,'虚线：2.0门限0.2；阴影：动态门限0.05–0.06',transform=ax.transAxes,va='top',fontsize=9)
box(axes[0,1],'final_entry_trigger_s',1000);axes[0,1].set(title='最后一次进入 → 触发',ylabel='时间（ms）')
box(axes[1,0],'used_time_s');axes[1,0].set(title='整次任务完成时间',ylabel='时间（s）')
box(axes[1,1],'first_entry_to_trigger_s',1000);axes[1,1].set(title='首次进入 → 最终触发（含退出与重入）',ylabel='时间（ms）')
fig.supxlabel('每点1试次，每种技术48次；箱体=P25–P75，中线=中位数，菱形=均值，须线=1.5倍IQR。原版为触发时缓存快照，经历准备与等待；两组为判定样本，触发机制不同。',fontsize=9)
fig.savefig(OUT/'figure1_distributions_with_magictap_20261116.png',dpi=170);plt.close(fig)
