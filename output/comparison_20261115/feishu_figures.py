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
box(axes[0,0],'trigger_speed',only=modes[:2]);axes[0,0].axhline(.2,color=colors[0],ls='--',lw=1);axes[0,0].axhspan(.05,.06,color=colors[1],alpha=.15);axes[0,0].set(title='触发判定速度（仅共享运动学的两种技术）',ylabel='速度（m/s）',ylim=(0,.23));axes[0,0].text(.03,.95,'虚线：2.0门限0.2；阴影：动态门限0.05–0.06',transform=axes[0,0].transAxes,va='top',fontsize=9)
box(axes[0,1],'final_entry_trigger_s',1000);axes[0,1].set(title='最后一次进入 → 触发',ylabel='时间（ms）')
box(axes[1,0],'used_time_s');axes[1,0].set(title='整次任务完成时间',ylabel='时间（s）')
box(axes[1,1],'first_entry_to_trigger_s',1000);axes[1,1].set(title='首次进入 → 最终触发（含退出与重入）',ylabel='时间（ms）')
fig.supxlabel('每点1试次，每种技术48次；箱体=P25–P75，中线=中位数，菱形=均值，须线=1.5倍IQR。原版触发速度字段缺失，未填零。',fontsize=9)
fig.savefig(OUT/'figure1_distributions_20261115.png',dpi=170);plt.close(fig)
fig,axes=plt.subplots(1,3,figsize=(15,5),layout='constrained');fig.suptitle('图2  目标条件、首次进入成功与重入成本',fontsize=18,fontweight='bold');x=np.arange(3)
for i,m in enumerate(modes):
    vs=[R[m]['by_id'][str(k)] for k in [1,2,3]]
    for ax,vals,fmt in [(axes[0],[v['used_time_s']['mean'] for v in vs],'%.2f'),(axes[1],[v['first_entry_successes']/16*100 for v in vs],None),(axes[2],[v['failed_entries'] for v in vs],'%d')]:
        b=ax.bar(x+(i-1)*.24,vals,.24,color=colors[i],alpha=.85,label=labels[i])
        ax.bar_label(b,labels=[f"{v['first_entry_successes']}/16" for v in vs] if fmt is None else None,fmt=fmt or '%g',padding=3,fontsize=9)
        ax.set_xticks(x,['ID1\n9 cm','ID2\n6 cm','ID3\n3 cm']);ax.grid(axis='y',alpha=.15)
axes[0].set(title='任务总耗时均值',ylabel='时间（s）',ylim=(0,1.95));axes[0].legend(frameon=False,fontsize=9)
axes[1].set(title='首次进入即成功',ylabel='试次比例（%）',ylim=(0,115));axes[2].set(title='未触发退出次数',ylabel='接触段数量',ylim=(0,8.5))
fig.supxlabel('每个条件16次；ID为任务条件编号。圆环半径依次25、30、35 cm，直径与距离同时变化。退出次数不等于用户主动取消次数。',fontsize=10)
fig.savefig(OUT/'figure2_conditions_20261115.png',dpi=170);plt.close(fig)
fig,axes=plt.subplots(1,3,figsize=(15,5),layout='constrained');fig.suptitle('图3  当前动态映射的贡献：同一批已观测轨迹回放',fontsize=17,fontweight='bold')
v=np.linspace(0,.7,200);axes[0].plot(v,.05+.01*np.clip(v/.6,0,1),color=colors[1],label='配置的映射曲线');ts=[t for t in T if t['mode']=='ixdlDynamic'];axes[0].scatter([float(t['previous_speed']) for t in ts],[float(t['speed_threshold']) for t in ts],s=20,color=colors[1],alpha=.6,label='48次实际触发');axes[0].set(xlabel='前一次速度（m/s）',ylabel='本次速度门限（m/s）',ylim=(.049,.061),title='触发时门限集中在低端');axes[0].legend(frameon=False,fontsize=9)
axes[1].bar(['同一样本触发','结束前尚未满足'],[44,4],color=[colors[1],'#B5BCC2']);axes[1].set(ylabel='试次数',ylim=(0,52),title='改为固定0.05，保持加速度<2');axes[1].text(0,45,'44/48（91.7%）',ha='center');axes[1].text(1,5,'4/48',ha='center')
ds=[p for p in P if p['mode']=='ixdlDynamic'];adv=np.array([float(p['magic2_advance_ms']) for p in ds]);axes[2].scatter(np.arange(1,49),adv,color=colors[0],s=25);axes[2].axhline(np.median(adv),color='#555',ls='--',lw=1,label=f'中位数 {np.median(adv):.1f} ms');axes[2].set(xlabel='动态会话试次序号',ylabel='更早满足条件的时间差（ms）',title='同轨迹改按2.0条件：45次更早、3次相同',ylim=(0,None));axes[2].legend(frameon=False,fontsize=9)
for ax in axes:ax.grid(axis='y',alpha=.15)
fig.supxlabel('回放止于各次实际触发，不生成后续动作；未满足属于轨迹截断，不能算最终失败。提前量不等于用户改用技术后的任务收益。',fontsize=10)
fig.savefig(OUT/'figure3_replay_20261115.png',dpi=170);plt.close(fig)
for m in modes:
    xs=[t for t in T if t['mode']==m];v=R[m]['overall'];print(m,'<=200ms',sum(float(t['final_entry_trigger_s'])<=.2 for t in xs),'<=500ms',sum(float(t['final_entry_trigger_s'])<=.5 for t in xs),'speed-zero',sum(t['trigger_speed']!='' and float(t['trigger_speed'])==0 for t in xs),'p95ms',v['final_entry_trigger_s']['p95']*1000,'sdms',v['final_entry_trigger_s']['sd']*1000)
print('3 figures saved')
