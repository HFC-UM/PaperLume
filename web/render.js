import MarkdownIt from "markdown-it";
import katex from "katex";
import {replaceMath} from "./math.js";

const md=new MarkdownIt({html:false,breaks:true,linkify:false,typographer:false,maxNesting:30});
md.disable(["link","image","autolink"]);
const escape=md.utils.escapeHtml;
md.renderer.rules.text=(tokens,i,options,env)=>{
  return escape(tokens[i].content).replace(env.pattern,(v,n)=>env.items[n]||v);
};
export function render(text, recover=false, previews=null) {
  let prefix="PLTEX";
  while (text.includes(prefix)) prefix+="X";
  const items=[], pattern=new RegExp(prefix+"([0-9]+)ZZ","g");
  let failed=0;
  const masked=replaceMath(text,({tex,block,raw})=>{
    let html;
    try {
      if (tex.length>8192 || items.length>=300) throw Error("size");
      const number=block && /\\tag\s*\{([0-9]+(?:\.\d+)?[a-z]?)\}\s*$/i.exec(tex);
      const preview=block && previews?.get(tex);
      if(number)tex=tex.slice(0,number.index);
      if(preview && /^[A-Za-z0-9+/]+={0,2}$/.test(preview)){
        html='<span class="formula-preview"><img alt="公式原图" src="data:image/png;base64,'+preview+'"><small>公式原图 · 识别结果待校对</small></span>';
      }else{
        html=katex.renderToString(tex,{displayMode:block,trust:false,maxExpand:500,maxSize:12,
          throwOnError:true,strict:"ignore",output:"htmlAndMathml"});
      }
      if(number)html='<span class="equation">'+html+'<span class="equation-no">('+escape(number[1])+')</span></span>';
    } catch {
      failed++;
      html='<code class="fallback" title="不支持此公式，已保留源码">'+escape(raw)+'</code>';
    }
    const marker=prefix+items.length+"ZZ";
    items.push(html);
    return marker;
  },recover);
  return {html:md.render(masked,{pattern,items}),total:items.length,failed};
}
