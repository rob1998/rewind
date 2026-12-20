const fs = require("node:fs");
const {createHash} = require("node:crypto");
let html=fs.readFileSync("index.html","utf8");
for(const asset of ["style.css","app.js"]){
 const version=createHash("sha256").update(fs.readFileSync(asset)).digest("hex").slice(0,14);
 html=html.replace(new RegExp('"'+asset.replace(".","\\.")+'(?:\\?v=[a-f0-9]+)?"'),'"'+asset+'?v='+version+'"');
}
fs.writeFileSync("index.html",html);
