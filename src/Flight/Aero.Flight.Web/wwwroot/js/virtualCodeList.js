// Keeps the highlighted row of a virtualized dropdown list (VirtualCodeSelect) in view. Rows have one fixed height,
// so the row's place is index * height even when its element is not in the page.
window.aeroVirtualList = {
    scrollTo: function (id, index, rowHeight) {
        var list = document.getElementById(id);
        if (!list) return;
        var top = index * rowHeight;
        if (top < list.scrollTop) list.scrollTop = top;
        else if (top + rowHeight > list.scrollTop + list.clientHeight) list.scrollTop = top + rowHeight - list.clientHeight;
    }
};
