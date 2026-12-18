using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GameJam.B4.Editor {
[InitializeOnLoad]
static class B4GameViewPreset {
    const string Flag="Library/B4GameViewPreset.request";
    static readonly BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static B4GameViewPreset(){if(File.Exists(Flag))EditorApplication.delayCall+=Auto;}
    static void Auto(){
        if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Auto;return;}
        if(!File.Exists(Flag))return;
        File.Delete(Flag);
        try { Apply(); } catch(Exception ex) {File.WriteAllText("Library/B4GameViewPreset.txt",ex.ToString());Debug.LogWarning(ex);}
    }
    [MenuItem("Tools/B4/Set Game View to 1920x1080")]
    static void Apply(){
        var asm=typeof(EditorWindow).Assembly;var g=asm.GetType("UnityEditor.GameView");
        var window=Resources.FindObjectsOfTypeAll(g).OfType<EditorWindow>().FirstOrDefault()??EditorWindow.GetWindow(g);
        var sizes=asm.GetType("UnityEditor.GameViewSizes");
        var groupType=asm.GetType("UnityEditor.GameViewSizeGroupType");
        var singleton=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",F).GetValue(null);
        var grouping=Enum.Parse(groupType,"Standalone");
        var group=sizes.GetMethod("GetGroup",F).Invoke(singleton,new[]{grouping});
        var gt=group.GetType();var get=gt.GetMethod("GetGameViewSize",F);
        int total=(int)gt.GetMethod("GetTotalCount",F).Invoke(group,null);
        int idx=-1;
        for(int i=0;i<total;i++){
          var item=get.Invoke(group,new object[]{i});var it=item.GetType();
          if((int)it.GetProperty("width",F).GetValue(item)==1920&&(int)it.GetProperty("height",F).GetValue(item)==1080){idx=i;break;}
        }
        if(idx<0){
          var sizeType=asm.GetType("UnityEditor.GameViewSizeType");var cn=asm.GetType("UnityEditor.GameViewSize").GetConstructor(F,null,new[]{sizeType,typeof(int),typeof(int),typeof(string)},null);
          var value=cn.Invoke(new object[]{Enum.Parse(sizeType,"FixedResolution"),1920,1080,"B4"});
          gt.GetMethod("AddCustomSize",F).Invoke(group,new[]{value});idx=total;
          sizes.GetMethod("SaveToHDD",F)?.Invoke(singleton,null);
        }
        var prop=g.GetProperty("selectedSizeIndex",F);prop.SetValue(window,idx);
        window.Repaint();
        var item2=get.Invoke(group,new object[]{(int)prop.GetValue(window)});
        var tt=item2.GetType();
        string val=tt.GetProperty("width",F).GetValue(item2)+"x"+tt.GetProperty("height",F).GetValue(item2);
        if(val!="1920x1080")throw new Exception("Game View could not select the requested preset: "+val);
        File.WriteAllText("Library/B4GameViewPreset.txt",val);
    }
}
}
