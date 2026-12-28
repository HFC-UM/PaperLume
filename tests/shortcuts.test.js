import test from "node:test";
import assert from "node:assert/strict";
import {shortcut,duplicate,defaults} from "../web/shortcuts.js";
test("Custom shortcuts and defaults",()=>{
  assert.equal(duplicate(Object.values(defaults)),undefined);
  assert.equal(shortcut({code:"F8"}),"F8");
  assert.equal(shortcut({code:"KeyQ",ctrlKey:true,shiftKey:true}),defaults.shot);
  assert.equal(shortcut({code:"NumpadEnter",ctrlKey:true}),defaults.translateKey);
  assert.equal(shortcut({code:"Comma",ctrlKey:true}),defaults.settingsKey);
  assert.equal(shortcut({code:"Digit5",altKey:true}),"Alt+5");
  assert.equal(duplicate(["","","F8","F8"]),"F8");
  assert.equal(duplicate(["",""]),undefined);
});
test("Typing, clipboard and reserved shortcuts stay available",()=>{
  for(const code of ["KeyX","KeyC","KeyV"])assert.equal(shortcut({code,ctrlKey:true}),"");
  for(const e of [{code:"KeyA"},{code:"F12"},{code:"F4",altKey:true},{code:"Enter"},{code:"KeyA",metaKey:true,ctrlKey:true}])
    assert.equal(shortcut(e),"");
});
