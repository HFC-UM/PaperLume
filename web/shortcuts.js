export const defaults={
  selection:"Ctrl+Q",shot:"Ctrl+Shift+Q",toggle:"Ctrl+Alt+Q",
  editKey:"Ctrl+E",translateKey:"Ctrl+Enter",imageKey:"Ctrl+O",newKey:"Ctrl+N",settingsKey:"Ctrl+,"
};
export const actions={editKey:"edit",translateKey:"translate",imageKey:"image",newKey:"new",settingsKey:"settings"};
export function shortcut(e){
  if(e.metaKey || e.isComposing)return "";
  const key=({Comma:",",NumpadEnter:"Enter"})[e.code]||e.code.replace(/^(Digit|Key)/,"");
  if(!/^F([1-9]|1[01])$/.test(key) && (!(e.ctrlKey||e.altKey)||!/^([A-Z0-9]|Enter|,)$/.test(key)))return "";
  const combo=[e.ctrlKey&&"Ctrl",e.altKey&&"Alt",e.shiftKey&&"Shift",key].filter(Boolean).join("+");
  return ["Ctrl+C","Ctrl+X","Ctrl+V","Alt+F4"].includes(combo)?"":combo;
}
export function duplicate(values){
  return values.find((v,i)=>v && values.indexOf(v)!==i);
}
