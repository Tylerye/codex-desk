using System;
using System.Collections.Generic;
using System.Linq;

namespace HarnessPanel {
// A projection only. The engine, confirmation and deletion always use the original IDs.
sealed class AccountLayout {
    internal sealed class Cell {
        internal Slot slot;
        internal int y,row,column,stride;
        internal string heading;
        internal int size;
    }
    internal readonly List<Cell> cells=new List<Cell>();
    internal readonly Dictionary<Guid,Cell> positions=new Dictionary<Guid,Cell>();
    internal readonly int pitch,columns;
    internal int height;
    internal const int Header=30,LineHeight=76;
    static string Plan(Slot s){return String.IsNullOrWhiteSpace(s.DisplayPlan)?null:s.DisplayPlan;}
    static double Key(Slot s,int order,DateTime now,DateTime floor){
        if(s.invalid || s.stale || s.pollFailed || s.measured<floor || !QuotaAdvice.Fresh(s.measured,now))
            return double.PositiveInfinity;
        if(s.SingleWindow)return QuotaAdvice.Live(s.LongValue,s.LongReset,now)?
            (order==2?(double)s.LongReset.Value.ToUniversalTime().Ticks:-s.LongValue.Value):double.PositiveInfinity;
        bool five=QuotaAdvice.Live(s.five,s.fiveReset,now),week=QuotaAdvice.Live(s.week,s.weekReset,now);
        if(order==2){
            long a=five?s.fiveReset.Value.ToUniversalTime().Ticks:long.MaxValue;
            long b=week?s.weekReset.Value.ToUniversalTime().Ticks:long.MaxValue;
            return five || week?Math.Min(a,b):double.PositiveInfinity;
        }
        // Rank by usable reserve, not by the larger of the two windows.
        return five && week?-Math.Min(s.five.Value,s.week.Value):double.PositiveInfinity;
    }
    internal AccountLayout(Slot[] slots,DeskSettings prefs,bool wide,DateTime now,DateTime floor){
        columns=wide && (prefs.accountGrid??slots.Length>=4)?2:1;
        pitch=wide && columns==1?LineHeight:116;
        IEnumerable<Slot> ordered=slots;
        if(prefs.Order==3)ordered=slots.OrderBy(s=>s.email,StringComparer.OrdinalIgnoreCase);
        else if(prefs.Order!=0)ordered=slots.OrderBy(s=>Key(s,prefs.Order,now,floor));
        var groups=ordered.GroupBy(s=>prefs.groupPlans?Plan(s):null)
            .OrderByDescending(g=>g.Any(s=>s.active)).ThenBy(g=>g.Key==null).ThenBy(g=>g.Key,StringComparer.OrdinalIgnoreCase);
        int row=0;
        foreach(var group in groups){
            int i=0;
            int stride=wide && prefs.groupPlans && group.Count()==1?LineHeight:pitch;
            if(prefs.groupPlans){height+=Header;row++;}
            int lines=(group.Count()+columns-1)/columns;
            foreach(var slot in group){
                var cell=new Cell{slot=slot,column=i/lines,row=row+i%lines,y=height+i%lines*stride,stride=stride};
                if(i==0 && prefs.groupPlans){cell.heading=group.Key??"Тариф неизвестен";cell.size=group.Count();}
                cells.Add(cell);positions.Add(slot.id,cell);i++;
            }
            height+=lines*stride;row+=lines;
        }
    }
    internal double ViewHeight(double available,bool grouped){
        double limit=Math.Min(available,(pitch==LineHeight?5:3)*pitch+(grouped?2*Header:0));
        // A heading belongs with its first row, even when a plan has just one profile.
        var last=cells.Where(c=>c.y+c.stride<=limit).OrderBy(c=>c.y).LastOrDefault();
        return last!=null?last.y+last.stride:Math.Max(pitch-7,Math.Min(height,limit));
    }
    internal bool Matches(AccountLayout other){
        return columns==other.columns && pitch==other.pitch && cells.Count==other.cells.Count &&
            cells.Zip(other.cells,(a,b)=>a.slot.id==b.slot.id && a.heading==b.heading && a.size==b.size).All(equal=>equal);
    }
}
}
