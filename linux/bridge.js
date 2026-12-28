window.paperHost = {
  postMessage(data){ window.webkit.messageHandlers.paper.postMessage(JSON.stringify(data)); },
  addEventListener(_, callback){ window.paperReceive = data => {
    if(data.type==="init" && data.persistent){
      el("secret").closest("label").firstChild.textContent="API Key（系统密钥环）";
      el("apiStatus").nextElementSibling.textContent="密钥按地址存入系统密钥环。图片在本机识别，待译文字发送给所选接口。";
    }
    callback({data});
  }; }
};
const el=id=>document.getElementById(id);
for(const id of ["stream","thinking","imageInput","selection","toggle","shot"])el(id).closest("label").hidden=true;
for(const id of ["imageInput","effortRow"])el(id).closest("label").nextElementSibling.hidden=true;
el("secret").closest("label").firstChild.textContent="API Key（仅当前会话）";
el("apiStatus").nextElementSibling.textContent="密钥仅保留到退出。图片由本机 Tesseract 识别，待译文字发送给所选接口。";
el("apiBtn").textContent="云端或本机兼容 API";
el("apiBtn").parentElement.style.gridTemplateColumns="1fr";
el("quit").textContent="退出纸译";
el("hide").title="最小化";
el("capture").title="截图识别 · Flameshot";

