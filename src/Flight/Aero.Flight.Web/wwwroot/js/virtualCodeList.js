// Keeps the highlighted row of a virtualized dropdown list (VirtualCodeSelect) in view. Rows have one fixed height,
// so the row's place is index * height even when its element is not in the page.
window.aeroVirtualList = {
    scrollTo: function (id, index, rowHeight) {
        var tries = 0;
        function scroll() {
            var list = document.getElementById(id);
            if (!list) { if (tries++ < 60) requestAnimationFrame(scroll); return; }
            var top = index * rowHeight;
            // Right after opening, the popover is not shown yet or Virtualize has not put its spacers in, so scrolling would be lost.
            var notReady = list.clientHeight === 0 || list.scrollHeight < top + rowHeight;
            if (notReady && tries++ < 60) { requestAnimationFrame(scroll); return; }
            if (top < list.scrollTop) list.scrollTop = top;
            else if (top + rowHeight > list.scrollTop + list.clientHeight) list.scrollTop = top + rowHeight - list.clientHeight;
        }
        scroll();
    }
};
