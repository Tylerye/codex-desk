using System;
using System.Runtime.InteropServices;

namespace HarnessPanel {
    // A command contains only a configured Windows virtual key and three modifier bits.
    // No key stream is sent to the panel, and neither helper accepts an action or an input sequence.
    internal sealed class VoiceKey {
        internal const int Ctrl=1,Alt=2,Shift=4;
        internal readonly int key,mods;
        internal VoiceKey(int vk,int modifiers){
            if(!Allowed(vk,modifiers))throw new ArgumentException("Unsupported shortcut");
            key=vk;mods=modifiers;
        }
        internal static bool Allowed(int vk,int m){
            if(m<0 || m>7 || vk<8 || vk>254 || vk==9 || vk==27 || (vk>=16 && vk<=18) ||
               vk==91 || vk==92 || vk==93 || vk==229 || vk==231 || vk==166 || vk==167)return false;
            if(vk>=160 && vk<=165)return m==0;
            if(m==Ctrl && (vk==32 || "ACVXZSRWQD".IndexOf((char)vk)>=0))return false;
            if(m==(Ctrl|Shift) && vk==68 || m==(Ctrl|Alt) && vk==46)return false;
            if(m==Alt && (vk==115 || vk==32 || vk==37 || vk==39 || vk==49 || vk==50))return false;
            return true;
        }
        internal static int Mask(int v){
            if(v==162 || v==163 || v==17)return Ctrl;
            if(v==164 || v==165 || v==18)return Alt;
            if(v==160 || v==161 || v==16)return Shift;
            return 0;
        }
        internal static int Normalize(int vk,int scan,bool extended){
            if(vk==16 || vk==160 || vk==161){
                int side=scan&0xff;
                return side==0x36?161:side==0x2A?160:vk;
            }
            if(vk==17)return extended?163:162;
            if(vk==18)return extended?165:164;
            return vk;
        }
        // Called only at the configured key's boundary. A held mouse button, extra modifier
        // or other key makes the gesture ineligible. Do not retain the user's keystrokes.
        internal bool Matches(Func<int,bool> down,bool releasing){
            if(down(91)||down(92))return false;
            int seen=0;
            for(int v=1;v<=254;v++){
                if(v==key || v==16 || v==17 || v==18 || v==229 || v==231)continue;
                if(!down(v))continue;
                int bit=Mask(v);
                if(bit==0 || (mods & bit)==0 || (seen & bit)!=0)return false;
                seen|=bit;
            }
            return releasing || seen==mods;
        }
        internal static bool NothingDown(Func<int,bool> down){
            for(int v=1;v<=254;v++)if(v!=229 && v!=231 && down(v))return false;
            return true;
        }
        [DllImport("user32.dll")]static extern int GetKeyboardLayoutList(int n,[Out] IntPtr[] layouts);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint MapVirtualKeyEx(uint key,uint type,IntPtr layout);
        internal static bool UseButton(IntPtr layout){
            uint letter=MapVirtualKeyEx(68,2,layout)&0x7fffffff;
            // Some Windows layouts report Latin VK names even for Cyrillic text.
            return (layout.ToInt64()&0x3ff)==0x19 || (letter!='D' && letter!='d');
        }
        internal static int VerifyLayouts(){
            int result=0;
            var layouts=new IntPtr[64];
            int n=GetKeyboardLayoutList(layouts.Length,layouts);
            for(int i=0;i<n;i++){
                var layout=layouts[i];
                int language=(int)(layout.ToInt64()&0x3ff);
                if(language!=0x19 && language!=9)continue;
                if(MapVirtualKeyEx(0x2a,3,layout)!=160 || MapVirtualKeyEx(0x36,3,layout)!=161 ||
                   language==0x19 && !UseButton(layout))return 8;
                result|=language==0x19?1:2;
            }
            return result;
        }
        internal static void Validate(){
            if(Allowed(32,Ctrl)||Allowed(68,Ctrl|Shift)||Allowed(160,Ctrl)||Allowed(49,Alt)||Allowed(9,Shift)
                || Allowed(27,0) || !Allowed(161,0) || !Allowed(120,Ctrl))throw new Exception("reserved");
            if(Normalize(16,42,false)!=160||Normalize(16,54,false)!=161||Normalize(17,0,true)!=163)
                throw new Exception("side");
            foreach(int key in new[]{160,161}){
                int other=key==160?161:160;
                var tap=new VoiceKey(key,0);
                if(Normalize(other,key==160?42:54,false)!=key || !tap.Matches(v=>v==16||v==key,false) ||
                   !tap.Matches(v=>v==key,true) || tap.Matches(v=>v==164||v==key,false) ||
                   tap.Matches(v=>v==162||v==key,true) || tap.Matches(v=>v==other||v==key,false))
                    throw new Exception("Layout switch vs single Shift");
            }
            for(int mask=0;mask<256;mask++){
                var assigned=new VoiceKey(120,Ctrl|Alt);
                Func<int,bool> holds=k=>(k==162 && (mask&1)!=0)||(k==164 && (mask&2)!=0)||
                    (k==161 && (mask&4)!=0)||(k==65 && (mask&8)!=0)||(k==2 && (mask&16)!=0)||
                    (k==91 && (mask&32)!=0)||(k==163 && (mask&64)!=0)||(k==120 && (mask&128)!=0);
                bool valid=(mask&0x3e)==2 && ((mask&65)==1 || (mask&65)==64);
                if(assigned.Matches(holds,false)!=valid)throw new Exception("overlap");
            }
        }
    }
}
