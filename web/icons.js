// The toolbar uses a common 24-unit stroke grid.
const icons={
 photo:"M5 3h14q2 0 2 2v14q0 2-2 2H5q-2 0-2-2V5q0-2 2-2M3 17l5-5 4 4 4-6 5 6M9 8a1 1 0 1 0 0 .01",
 pin:"M8 3h8m-7 0v7l-4 5h14l-4-5V3M12 15v6",
 layout:"M5 4h14q2 0 2 2v12q0 2-2 2H5q-2 0-2-2V6q0-2 2-2M12 4v16",
 gear:"M4 6h7m4 0h5M4 12h2m4 0h10M4 18h10m4 0h2M11 4v4m-5 2v4m8 2v4",
 min:"M5 12h14",close:"M6 6l12 12M18 6 6 18",minus:"M5 12h14",plus:"M5 12h14M12 5v14",
 edit:"M14 6l4 4M4 20l4.5-1 12-12a2 2 0 0 0 0-3l-1-1a2 2 0 0 0-3 0l-12 12z",
 copy:"M10 8h9q2 0 2 2v9q0 2-2 2h-9q-2 0-2-2v-9q0-2 2-2M15 5V4q0-1-2-1H5q-2 0-2 2v8q0 2 2 2",
 down:"M6 9l6 6 6-6",code:"M7 7l-5 5 5 5m10-10 5 5-5 5M14 4l-4 16",
 new:"M14 3H6Q4 3 4 5v14q0 2 2 2h12q2 0 2-2V9l-6-6v6h6M8 14h8m-4-4v8",
 paste:"M8 5H6q-2 0-2 2v12q0 2 2 2h12q2 0 2-2V7q0-2-2-2h-2M8 3h8v4H8zM8 12h8m-8 4h5",
 scan:"M3 8V5q0-2 2-2h3m8 0h3q2 0 2 2v3m0 8v3q0 2-2 2h-3m-8 0H5q-2 0-2-2v-3M7 9h10m-5 0v7m-3 0h6",
 arrow:"M4 12h16m-6-6 6 6-6 6",book:"M12 6Q7 3 2 5v14q5-2 10 1 5-3 10-1V5q-5-2-10 1v14",
 stop:"M6 6h12v12H6z",check:"M4 12l5 5L20 6"
};
export function setIcon(el,name){
  el.querySelector("svg")?.remove();
  el.insertAdjacentHTML("afterbegin",'<svg aria-hidden="true" class="icon" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"><path d="'+icons[name]+'"/></svg>');
  if(el.title)el.setAttribute("aria-label",el.title);
}
