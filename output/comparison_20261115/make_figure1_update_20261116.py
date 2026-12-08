from pathlib import Path
p=Path(r'D:\HLStudy4_22\output\comparison_20261115\feishu_figures.py')
s=p.read_text(encoding='utf-8')
line="fig,axes=plt.subplots(1,3,figsize=(15,5),layout='constrained');fig.suptitle('图2"
s=s[:s.index(line)]
insert='''\nraw = Path(r"D:\\2026.7.18PilotStudy\\MagicTap2.0与动态阈值对比分析_20261025\\原始数据11.15\\Magictap\\20261115-21-13-44\\20261115-21-13-44-attribution-entry-summary.csv")\nwith raw.open(encoding="utf-8-sig", newline="") as f:\n    entries = list(csv.DictReader(f))\nentries = [r for r in entries if r["experimentStarted"] == "1" and r["outcome"] == "trigger"]\nassert len(entries) == 48 and len({int(r["trialSequence"]) for r in entries}) == 48\nassert {int(r["trialSequence"]) for r in entries} == set(range(1, 49))\noriginal_speeds = np.array([json.loads(r["decisionJson"])["indexSpeed"] for r in entries], dtype=float)\nassert np.isfinite(original_speeds).all() and (original_speeds >= 0).all()\nassert all(r["reason"] == "legacy_complete_selection" and r["observationBasis"] == "cached_legacy_callbacks" for r in entries)\nprint("Magic Tap event speeds:", len(original_speeds), "mean", original_speeds.mean(), "median", np.median(original_speeds), "min", original_speeds.min(), "max", original_speeds.max())\n'''
needle="plt.rcParams.update("
s=s.replace(needle,insert+needle,1)
old="box(axes[0,0],'trigger_speed',only=modes[:2]);axes[0,0].axhline(.2,color=colors[0],ls='--',lw=1);axes[0,0].axhspan(.05,.06,color=colors[1],alpha=.15);axes[0,0].set(title='触发判定速度（仅共享运动学的两种技术）',ylabel='速度（m/s）',ylim=(0,.23));axes[0,0].text(.03,.95,'虚线：2.0门限0.2；阴影：动态门限0.05–0.06',transform=axes[0,0].transAxes,va='top',fontsize=9)"
new="""box(axes[0,0],'trigger_speed',only=modes[:2]); ax = axes[0,0]; c = colors[2]
ax.boxplot([original_speeds], positions=[2], widths=.5, patch_artist=True, showfliers=False, showmeans=True,
           boxprops={'facecolor':c,'alpha':.18,'edgecolor':c}, medianprops={'color':'#222','linewidth':1.5},
           whiskerprops={'color':c}, capprops={'color':c}, meanprops={'marker':'D','markerfacecolor':'white','markeredgecolor':'#222','markersize':5})
ax.scatter(2+np.random.default_rng(1116).uniform(-.15,.15,len(original_speeds)),original_speeds,color=c,s=16,alpha=.7,edgecolors='none',zorder=3)
ax.set_xticks([0,1,2],['Magic Tap 2.0\\n判定样本','动态阈值\\n判定样本','原版 Magic Tap\\n触发时快照'])
ax.axhline(.2,color=colors[0],ls='--',lw=1);ax.axhspan(.05,.06,color=colors[1],alpha=.15)
ax.set(title='触发时食指速度',ylabel='速度（m/s）',ylim=(0,.32));ax.text(.03,.95,'虚线：2.0门限0.2；阴影：动态门限0.05–0.06',transform=ax.transAxes,va='top',fontsize=9)"""
assert old in s
s=s.replace(old,new)
s=s.replace('原版触发速度字段缺失，未填零。','原版为触发时缓存快照，经历准备与等待；两组为判定样本，触发机制不同。')
s=s.replace("figure1_distributions_20261115.png", "figure1_distributions_with_magictap_20261116.png")
out=p.with_name('feishu_figure1_with_magictap_20261116.py')
out.write_text(s,encoding='utf-8')
print('Created',out)
