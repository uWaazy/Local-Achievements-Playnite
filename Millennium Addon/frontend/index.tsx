import { definePlugin } from "millennium";
import {
    selection,
    progress,
    iconUrl,
    isRare,
    isHighlighted,
    formatPlaytime,
    formatLastSession,
    groupActivity
} from "./progress.mjs";
import { LA_STYLES } from "./styles";

const dict = {
    pt: {
        lastSession: "Última sessão",
        achievements: "Conquistas",
        activity: "Atividade",
        about: "Sobre o jogo",
        showMore: "Ver mais",
        showLess: "Mostrar menos",
        viewAll: "Ver todas as conquistas",
        allEarned: (t: number) => `Você alcançou todas as ${t} conquistas!`,
        partialEarned: (c: number, t: number) => `Você alcançou ${c}/${t} conquistas`,
        modalBanner: (c: number, t: number) => `${c}/${t} conquistas alcançadas`,
        rareTag: (n: number) => `${n} ${n === 1 ? "rara" : "raras"}`,
        secret: "Conquista secreta",
        locked: "Bloqueada",
        unlockedOn: "Alcançada em ",
        unlockedHeader: "Conquistas alcançadas",
        lockedHeader: "Conquistas bloqueadas",
        filterAll: "Todas as conquistas",
        filterEarned: "Alcançadas",
        filterLocked: "Bloqueadas",
        sortDate: "Data alcançada",
        sortName: "Nome (A–Z)",
        sortRarity: "Raridade",
        searchPlaceholder: "Buscar...",
        developer: "Desenvolvedor",
        publisher: "Distribuidora",
        genres: "Gêneros",
        release: "Lançamento",
        playtimeLabel: "Tempo de uso: ",
        hours: "horas",
        minutes: "min",
        today: "hoje",
        yesterday: "ontem",
        todayCap: "Hoje",
        yesterdayCap: "Ontem",
        you: "Você",
        earnedVerb: "conquistou",
        earnedMany: (n: number) => `alcançou ${n} conquistas`,
        loadMoreActivity: "Mostrar mais atividade",
        noActivity: "Nenhuma conquista desbloqueada ainda.",
        noMatches: "Nenhuma conquista encontrada.",
        newAchievements: "Novas conquistas",
        pluginHint: "Abra um atalho vinculado no Playnite para ver o progresso local na biblioteca Steam."
    },
    en: {
        lastSession: "Last played",
        achievements: "Achievements",
        activity: "Activity",
        about: "About the game",
        showMore: "Show more",
        showLess: "Show less",
        viewAll: "View all achievements",
        allEarned: (t: number) => `You've unlocked all ${t} achievements!`,
        partialEarned: (c: number, t: number) => `You've unlocked ${c}/${t} achievements`,
        modalBanner: (c: number, t: number) => `${c}/${t} achievements earned`,
        rareTag: (n: number) => `${n} rare`,
        secret: "Secret achievement",
        locked: "Locked",
        unlockedOn: "Unlocked on ",
        unlockedHeader: "Unlocked achievements",
        lockedHeader: "Locked achievements",
        filterAll: "All achievements",
        filterEarned: "Unlocked",
        filterLocked: "Locked",
        sortDate: "Date unlocked",
        sortName: "Name (A–Z)",
        sortRarity: "Rarity",
        searchPlaceholder: "Search...",
        developer: "Developer",
        publisher: "Publisher",
        genres: "Genres",
        release: "Release date",
        playtimeLabel: "Playtime: ",
        hours: "hours",
        minutes: "min",
        today: "today",
        yesterday: "yesterday",
        todayCap: "Today",
        yesterdayCap: "Yesterday",
        you: "You",
        earnedVerb: "unlocked",
        earnedMany: (n: number) => `unlocked ${n} achievements`,
        loadMoreActivity: "Show more activity",
        noActivity: "No achievements unlocked yet.",
        noMatches: "No matching achievements.",
        newAchievements: "New achievements",
        pluginHint: "Open a shortcut linked through Playnite to view local progress in your Steam library."
    },
    es: {
        lastSession: "Última sesión",
        achievements: "Logros",
        activity: "Actividad",
        about: "Acerca del juego",
        showMore: "Ver más",
        showLess: "Mostrar menos",
        viewAll: "Ver todos los logros",
        allEarned: (t: number) => `¡Has desbloqueado los ${t} logros!`,
        partialEarned: (c: number, t: number) => `Has desbloqueado ${c}/${t} logros`,
        modalBanner: (c: number, t: number) => `${c}/${t} logros desbloqueados`,
        rareTag: (n: number) => `${n} ${n === 1 ? "raro" : "raros"}`,
        secret: "Logro secreto",
        locked: "Bloqueado",
        unlockedOn: "Desbloqueado el ",
        unlockedHeader: "Logros desbloqueados",
        lockedHeader: "Logros bloqueados",
        filterAll: "Todos los logros",
        filterEarned: "Desbloqueados",
        filterLocked: "Bloqueados",
        sortDate: "Fecha de desbloqueo",
        sortName: "Nombre (A–Z)",
        sortRarity: "Rareza",
        searchPlaceholder: "Buscar...",
        developer: "Desarrollador",
        publisher: "Editor",
        genres: "Géneros",
        release: "Lanzamiento",
        playtimeLabel: "Tiempo de juego: ",
        hours: "horas",
        minutes: "min",
        today: "hoy",
        yesterday: "ayer",
        todayCap: "Hoy",
        yesterdayCap: "Ayer",
        you: "Tú",
        earnedVerb: "desbloqueó",
        earnedMany: (n: number) => `desbloqueó ${n} logros`,
        loadMoreActivity: "Mostrar más actividad",
        noActivity: "Aún no hay logros desbloqueados.",
        noMatches: "No se encontraron logros.",
        newAchievements: "Nuevos logros",
        pluginHint: "Abre un acceso directo vinculado con Playnite para ver el progreso local en la biblioteca de Steam."
    }
};

const langKey = (navigator.language || "en").slice(0, 2) as keyof typeof dict;
const L = dict[langKey] ?? dict.en;
const locale = navigator.language || "en-US";
const host = window as any;
const SVG_NS = "http://www.w3.org/2000/svg";

let lastStatus = "";
function status(state: string) {
    if (lastStatus === state) return;
    lastStatus = state;
    void backend.panelStatus(state).catch(() => { lastStatus = ""; });
}

function getDocuments(): Document[] {
    const docs = new Set<Document>([document]);
    for (const popup of host.g_PopupManager?.GetPopups?.() ?? []) {
        try { if (popup.window?.document) docs.add(popup.window.document); } catch {}
    }
    return Array.from(docs);
}

function ensureStyles(doc: Document) {
    if (doc.querySelector("style[data-la-style='true']")) return;
    const style = doc.createElement("style");
    style.dataset.laStyle = "true";
    style.textContent = LA_STYLES;
    (doc.head || doc.documentElement).appendChild(style);
}

function current() {
    const manager = host.MainWindowBrowserManager;
    const path = manager?.m_history?.location?.pathname || manager?.m_lastLocation?.pathname || "";
    const steamId = host.App?.m_CurrentUser?.strSteamID ||
        host.g_FriendsUIApp?.m_FriendStore?.GetLocalPlayer?.()?.GetSteamIDAsString?.() ||
        host.g_FriendsUIApp?.currentUserSteamID?.ConvertTo64BitString?.();
    const id = selection(path, steamId);
    if (!id) {
        const route = path.replace(/[^a-z/]/gi, "").split("/").slice(0, 3).join("-");
        status("waiting" + route + " user-" + Boolean(steamId) + " manager-" + Boolean(manager));
    }
    return id;
}

function getPersonaName(): string {
    try {
        const name = host.g_FriendsUIApp?.m_FriendStore?.GetLocalPlayer?.()?.display_name ||
            host.App?.m_CurrentUser?.strAccountName;
        if (typeof name === "string" && name.trim()) return name.trim();
    } catch {}
    return L.you;
}

function promoteDashedBox(el: HTMLElement): HTMLElement {
    const win = el.ownerDocument.defaultView;
    let cur: HTMLElement = el;
    for (let i = 0; i < 3 && cur.parentElement && cur.parentElement !== el.ownerDocument.body; i++) {
        const style = win?.getComputedStyle(cur);
        if (style && style.borderStyle.includes("dashed")) return cur;
        const pStyle = win?.getComputedStyle(cur.parentElement);
        if (pStyle && pStyle.borderStyle.includes("dashed")) return cur.parentElement;
        cur = cur.parentElement;
    }
    return el;
}

function findLeftAnchor(): HTMLElement | undefined {
    for (const doc of getDocuments()) {
        const existing = doc.querySelector<HTMLElement>("[data-la-host-anchor='true']");
        if (existing && existing.isConnected) return existing;
        for (const el of doc.querySelectorAll<HTMLElement>(".Mt-q5bmB8q4-, .LiA21oInTVQ-, [class*='ShortcutExplanation']")) {
            if (el.isConnected && el.getClientRects().length) return promoteDashedBox(el);
        }
        if (!doc.body) continue;
        const walker = doc.createTreeWalker(doc.body, 4);
        while (walker.nextNode()) {
            const node = walker.currentNode;
            if (!/algumas informações detalhadas sobre|some detailed information on|some detailed information about|información detallada sobre/i.test(node.nodeValue || "")) continue;
            const block = node.parentElement?.closest("div");
            if (block && block.getClientRects().length) return promoteDashedBox(block);
        }
    }
}

function findSidebarTarget(doc: Document): HTMLElement | undefined {
    if (!doc.body) return undefined;
    const vw = doc.documentElement.clientWidth || 1280;
    const walker = doc.createTreeWalker(doc.body, 4);
    const headingRegex = /^\s*(anotações|notes|notas|gravações e capturas de tela|recordings\s*&\s*screenshots|grabaciones y capturas de pantalla)\s*$/i;
    let best: HTMLElement | undefined;
    while (walker.nextNode()) {
        const text = walker.currentNode.nodeValue || "";
        if (!headingRegex.test(text)) continue;
        const el = walker.currentNode.parentElement;
        if (!el || !el.getClientRects().length) continue;
        const rect = el.getBoundingClientRect();
        if (rect.left < vw * 0.45) continue;
        let section: HTMLElement = el;
        while (section.parentElement && section.parentElement !== doc.body) {
            const p = section.parentElement;
            const pRect = p.getBoundingClientRect();
            const sRect = section.getBoundingClientRect();
            if (pRect.width > 560 || pRect.width > vw * 0.48) break;
            if (sRect.height >= 72 && p.children.length >= 2 && pRect.height > sRect.height + 60) break;
            section = p;
        }
        if (!best || section.getBoundingClientRect().top < best.getBoundingClientRect().top) {
            best = section;
        }
    }
    return best;
}

function findPlaybarTarget(doc: Document): { anchor: HTMLElement; achAnchor: HTMLElement; mode: "around-playtime" | "after-play"; hasLastPlayed: boolean; domPlaytime: string } | undefined {
    if (!doc.body) return undefined;
    const win = doc.defaultView;
    const playtimeRegex = /^\s*(tempo de jogo|play\s*time|tiempo de juego)\s*$/i;
    const playBtnRegex = /^\s*(jogar|play|jugar|parar|stop|detener|iniciar|launch)\s*$/i;
    const playContainsRegex = /(jogar|play|jugar|parar|stop|detener|iniciar|launch)/i;
    const lastPlayedRegex = /(última sessão|last played|última sesión)/i;

    const isHorizontalRow = (el: HTMLElement) => {
        const st = win?.getComputedStyle(el);
        return Boolean(st && (st.display.includes("flex") || st.display.includes("grid")) && st.flexDirection !== "column");
    };

    const walker = doc.createTreeWalker(doc.body, 4);
    while (walker.nextNode()) {
        const text = walker.currentNode.nodeValue || "";
        if (!playtimeRegex.test(text)) continue;
        const labelEl = walker.currentNode.parentElement;
        if (!labelEl || !labelEl.getClientRects().length) continue;
        const rect = labelEl.getBoundingClientRect();
        if (rect.top < 120 || rect.top > 950) continue;

        let stat: HTMLElement = labelEl;
        let compactStat: HTMLElement = labelEl;
        let rawStat = "";
        for (let depth = 0; depth < 10 && stat.parentElement && stat.parentElement !== doc.body; depth++) {
            const p = stat.parentElement;
            const statText = (stat.textContent || "").trim();
            const hasNumber = /\d/.test(statText);
            if (hasNumber && !rawStat) {
                rawStat = statText.replace(/tempo de jogo|play\s*time|tiempo de juego/i, "").trim();
            }
            const sRect = stat.getBoundingClientRect();
            const pRect = p.getBoundingClientRect();
            if (hasNumber && sRect.width > 0 && sRect.width <= 260) {
                compactStat = stat;
            }
            if (pRect.height > 150) break;
            if (hasNumber && isHorizontalRow(p) && p.children.length >= 2 && (playContainsRegex.test(p.textContent || "") || pRect.width >= sRect.width + 80)) {
                const achAnchor = sRect.width > 260 && compactStat !== stat && stat.contains(compactStat) ? compactStat : stat;
                return {
                    anchor: stat,
                    achAnchor,
                    mode: "around-playtime",
                    hasLastPlayed: lastPlayedRegex.test(p.textContent || ""),
                    domPlaytime: rawStat
                };
            }
            stat = p;
        }
    }

    const btnWalker = doc.createTreeWalker(doc.body, 4);
    while (btnWalker.nextNode()) {
        const text = btnWalker.currentNode.nodeValue || "";
        if (!playBtnRegex.test(text)) continue;
        const el = btnWalker.currentNode.parentElement;
        if (!el || !el.getClientRects().length) continue;
        const rect = el.getBoundingClientRect();
        if (rect.top < 150 || rect.top > 950) continue;
        let btn: HTMLElement = el;
        for (let depth = 0; depth < 8 && btn.parentElement && btn.parentElement !== doc.body; depth++) {
            const p = btn.parentElement;
            const bRect = btn.getBoundingClientRect();
            const pRect = p.getBoundingClientRect();
            if (pRect.height > 150) break;
            if (isHorizontalRow(p) && pRect.width >= bRect.width + 150 && bRect.width >= 70 && bRect.width <= 340) {
                return {
                    anchor: btn,
                    achAnchor: btn,
                    mode: "after-play",
                    hasLastPlayed: lastPlayedRegex.test(p.textContent || ""),
                    domPlaytime: ""
                };
            }
            btn = p;
        }
    }
    return undefined;
}

function findCoverUrl(doc: Document, appId: number): string {
    const imgs = doc.querySelectorAll<HTMLImageElement>("img");
    const suffix = `${appId}p.`;
    for (const img of imgs) {
        const src = img.currentSrc || img.src || "";
        if (src.includes(suffix)) return src;
    }
    for (const img of imgs) {
        const src = img.currentSrc || img.src || "";
        if (src.includes(`/${appId}_hero`) || src.includes(`/${appId}.`)) return src;
    }
    return "";
}

function el<K extends keyof HTMLElementTagNameMap>(
    doc: Document,
    tag: K,
    className?: string,
    text?: string
): HTMLElementTagNameMap[K] {
    const node = doc.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
}

function createRibbonSvg(doc: Document, perfect: boolean): SVGSVGElement {
    const svg = doc.createElementNS(SVG_NS, "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("width", "22");
    svg.setAttribute("height", "22");
    svg.setAttribute("aria-hidden", "true");
    const color = perfect ? "#1a9fff" : "#8b929a";

    const tails = doc.createElementNS(SVG_NS, "path");
    tails.setAttribute("d", "M8 14.5L6.5 22l5.5-2.6L17.5 22 16 14.5z");
    tails.setAttribute("fill", perfect ? "#1478cc" : "#676f78");
    svg.appendChild(tails);

    const medal = doc.createElementNS(SVG_NS, "circle");
    medal.setAttribute("cx", "12");
    medal.setAttribute("cy", "9.5");
    medal.setAttribute("r", "6.5");
    medal.setAttribute("fill", color);
    svg.appendChild(medal);

    if (perfect) {
        const core = doc.createElementNS(SVG_NS, "circle");
        core.setAttribute("cx", "12");
        core.setAttribute("cy", "9.5");
        core.setAttribute("r", "3.4");
        core.setAttribute("fill", "#f5c542");
        svg.appendChild(core);
    } else {
        const star = doc.createElementNS(SVG_NS, "path");
        star.setAttribute("d", "M12 5.6l1.15 2.33 2.57.37-1.86 1.81.44 2.56L12 11.46l-2.3 1.21.44-2.56-1.86-1.81 2.57-.37z");
        star.setAttribute("fill", "#222933");
        svg.appendChild(star);
    }

    return svg;
}

function createLockSvg(doc: Document): SVGSVGElement {
    const svg = doc.createElementNS(SVG_NS, "svg");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("width", "20");
    svg.setAttribute("height", "20");
    svg.setAttribute("aria-hidden", "true");
    const path = doc.createElementNS(SVG_NS, "path");
    path.setAttribute("fill", "#6c7682");
    path.setAttribute("d", "M17 10h-1V8a4 4 0 0 0-8 0v2H7a2 2 0 0 0-2 2v7a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2v-7a2 2 0 0 0-2-2zm-7-2a2 2 0 1 1 4 0v2h-4V8z");
    svg.appendChild(path);
    return svg;
}

function createAchievementIcon(doc: Document, item: any, completedAll: boolean, large = false): HTMLElement {
    const highlighted = isHighlighted(item, completedAll);
    const wrap = el(
        doc,
        "div",
        "la-icon-wrap" + (large ? " la-icon-wrap-lg" : "") + (highlighted ? " la-icon-glow" : "")
    );
    const url = iconUrl(item.earned ? item.icon : (item.lockedIcon || item.icon));
    if (url && !item.hidden) {
        const img = doc.createElement("img");
        img.loading = "lazy";
        img.referrerPolicy = "no-referrer";
        img.alt = "";
        if (!item.earned) img.className = "la-icon-locked";
        img.onerror = () => {
            img.remove();
            if (!wrap.firstChild) wrap.appendChild(createLockSvg(doc));
        };
        img.src = url;
        wrap.appendChild(img);
    } else {
        wrap.appendChild(createLockSvg(doc));
    }
    return wrap;
}

function formatFullDate(stamp: number): string {
    return new Intl.DateTimeFormat(locale, {
        day: "numeric",
        month: "short",
        year: "numeric",
        hour: "2-digit",
        minute: "2-digit"
    }).format(new Date(stamp));
}

function formatTimeOnly(stamp: number): string {
    return new Intl.DateTimeFormat(locale, {
        hour: "2-digit",
        minute: "2-digit"
    }).format(new Date(stamp));
}

function openAchievementsModal(
    doc: Document,
    data: any,
    stats: ReturnType<typeof progress>,
    appId: number,
    domPlaytime: string,
    onClose: () => void
): HTMLElement {
    const existing = doc.querySelector("[data-la-modal='true']");
    existing?.remove();

    const backdrop = el(doc, "div", "la-modal-backdrop");
    backdrop.dataset.laModal = "true";

    const modal = el(doc, "div", "la-modal");
    modal.setAttribute("role", "dialog");
    modal.setAttribute("aria-modal", "true");

    const close = () => {
        doc.removeEventListener("keydown", onKey);
        backdrop.remove();
        onClose();
    };
    const onKey = (ev: KeyboardEvent) => {
        if (ev.key === "Escape") close();
    };
    doc.addEventListener("keydown", onKey);
    backdrop.addEventListener("click", (ev) => {
        if (ev.target === backdrop) close();
    });

    const closeBtn = el(doc, "button", "la-modal-close", "×");
    closeBtn.type = "button";
    closeBtn.addEventListener("click", close);
    modal.appendChild(closeBtn);

    const hero = el(doc, "div", "la-modal-hero");
    const coverBox = el(doc, "div", "la-modal-cover");
    const coverUrl = findCoverUrl(doc, appId);
    if (coverUrl) {
        const img = doc.createElement("img");
        img.src = coverUrl;
        img.alt = "";
        img.onerror = () => {
            img.remove();
            coverBox.appendChild(el(doc, "div", "la-modal-monogram", (data.name || "LA").slice(0, 2).toUpperCase()));
        };
        coverBox.appendChild(img);
    } else {
        coverBox.appendChild(el(doc, "div", "la-modal-monogram", (data.name || "LA").slice(0, 2).toUpperCase()));
    }
    hero.appendChild(coverBox);

    const headInfo = el(doc, "div", "la-modal-head-info");
    headInfo.appendChild(el(doc, "h2", "la-modal-title", data.name || L.achievements));

    const playStr = formatPlaytime(data.playtime, locale, L.hours, L.minutes) || domPlaytime;
    const subParts = [`${L.achievements}: ${stats.count} / ${stats.total}`];
    if (playStr) subParts.push(`${L.playtimeLabel}${playStr}`);
    headInfo.appendChild(el(doc, "div", "la-modal-sub", subParts.join("  |  ")));

    const banner = el(doc, "div", "la-modal-banner");
    const bannerTop = el(doc, "div", "la-modal-banner-top");
    const bannerLeft = el(doc, "div", "la-modal-banner-left");
    const ribbonWrap = el(doc, "span", "la-ribbon" + (stats.completed ? " la-ribbon-perfect" : ""));
    ribbonWrap.appendChild(createRibbonSvg(doc, stats.completed));
    bannerLeft.appendChild(ribbonWrap);
    bannerLeft.appendChild(doc.createTextNode(L.modalBanner(stats.count, stats.total) + " "));
    bannerLeft.appendChild(el(doc, "span", "", `(${stats.percentage}%)`));
    bannerTop.appendChild(bannerLeft);

    if (stats.rareCount > 0) {
        bannerTop.appendChild(el(doc, "div", "la-modal-rare-tag", L.rareTag(stats.rareCount)));
    }
    banner.appendChild(bannerTop);

    const track = el(doc, "div", "la-ach-bar-track");
    const fill = el(doc, "div", "la-ach-bar-fill" + (stats.completed ? " la-ach-bar-fill-perfect" : ""));
    fill.style.width = `${stats.percentage}%`;
    track.appendChild(fill);
    banner.appendChild(track);
    headInfo.appendChild(banner);
    hero.appendChild(headInfo);
    modal.appendChild(hero);

    const controls = el(doc, "div", "la-modal-controls");
    const leftControls = el(doc, "div", "la-modal-controls-group");

    const filterSel = el(doc, "select", "la-select");
    for (const [val, text] of [["all", L.filterAll], ["earned", L.filterEarned], ["locked", L.filterLocked]]) {
        const opt = doc.createElement("option");
        opt.value = val;
        opt.textContent = text;
        filterSel.appendChild(opt);
    }

    const sortSel = el(doc, "select", "la-select");
    const sortOptions: [string, string][] = [["date", L.sortDate], ["name", L.sortName]];
    if (stats.items.some(i => typeof i.percent === "number")) {
        sortOptions.push(["rarity", L.sortRarity]);
    }
    for (const [val, text] of sortOptions) {
        const opt = doc.createElement("option");
        opt.value = val;
        opt.textContent = text;
        sortSel.appendChild(opt);
    }

    leftControls.appendChild(filterSel);
    leftControls.appendChild(sortSel);
    controls.appendChild(leftControls);

    const search = el(doc, "input", "la-search");
    search.type = "search";
    search.placeholder = L.searchPlaceholder;
    controls.appendChild(search);
    modal.appendChild(controls);

    const body = el(doc, "div", "la-modal-body");
    modal.appendChild(body);

    const renderList = () => {
        body.textContent = "";
        const q = search.value.trim().toLowerCase();
        const mode = filterSel.value;
        const sort = sortSel.value;

        const filtered = stats.items.filter(item => {
            if (mode === "earned" && !item.earned) return false;
            if (mode === "locked" && item.earned) return false;
            if (!q) return true;
            const title = (item.hidden ? L.secret : item.name || "").toLowerCase();
            const desc = (item.hidden ? "" : item.description || "").toLowerCase();
            return title.includes(q) || desc.includes(q);
        });

        const compare = (a: any, b: any) => {
            if (sort === "name") {
                return (a.hidden ? L.secret : a.name || "").localeCompare(b.hidden ? L.secret : b.name || "", locale);
            }
            if (sort === "rarity") {
                const pa = typeof a.percent === "number" ? a.percent : 999;
                const pb = typeof b.percent === "number" ? b.percent : 999;
                return pa - pb;
            }
            return b.stamp - a.stamp;
        };

        const unlocked = filtered.filter(i => i.earned).sort(compare);
        const locked = filtered.filter(i => !i.earned).sort(compare);

        if (!unlocked.length && !locked.length) {
            body.appendChild(el(doc, "div", "la-empty-state", L.noMatches));
            return;
        }

        const appendRow = (item: any) => {
            const row = el(doc, "div", "la-modal-row");
            row.appendChild(createAchievementIcon(doc, item, stats.completed, true));

            const rowBody = el(doc, "div", "la-modal-row-body");
            rowBody.appendChild(el(
                doc,
                "div",
                "la-modal-row-name" + (item.earned ? "" : " la-modal-row-name-locked"),
                item.hidden ? L.secret : item.name
            ));
            if (!item.hidden && item.description) {
                rowBody.appendChild(el(doc, "div", "la-modal-row-desc", item.description));
            }
            if (!item.earned && !item.hidden && typeof item.progressMax === "number" && item.progressMax > 0 && typeof item.progressValue === "number") {
                const prog = el(doc, "div", "la-modal-row-prog");
                const pTrack = el(doc, "div", "la-modal-row-prog-track");
                const pFill = el(doc, "div", "la-modal-row-prog-fill");
                const pct = Math.max(0, Math.min(100, Math.round((item.progressValue / item.progressMax) * 100)));
                pFill.style.width = `${pct}%`;
                pTrack.appendChild(pFill);
                prog.appendChild(pTrack);
                prog.appendChild(el(doc, "span", "la-modal-row-prog-label", `${item.progressValue} / ${item.progressMax}`));
                rowBody.appendChild(prog);
            }
            row.appendChild(rowBody);

            const right = el(doc, "div", "la-modal-row-right");
            right.appendChild(el(doc, "div", "", item.earned ? `${L.unlockedOn}${formatFullDate(item.stamp)}` : L.locked));
            if (typeof item.percent === "number" && item.percent > 0) {
                const rarePct = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(item.percent);
                right.appendChild(el(doc, "div", isRare(item) ? "la-modal-row-rare" : "", `${rarePct}%`));
            }
            row.appendChild(right);
            body.appendChild(row);
        };

        if (unlocked.length) {
            body.appendChild(el(doc, "div", "la-modal-group-title", `${L.unlockedHeader} (${unlocked.length})`));
            for (const item of unlocked) appendRow(item);
        }
        if (locked.length) {
            body.appendChild(el(
                doc,
                "div",
                "la-modal-group-title" + (unlocked.length ? " la-modal-group-title-spaced" : ""),
                `${L.lockedHeader} (${locked.length})`
            ));
            for (const item of locked) appendRow(item);
        }
    };

    filterSel.addEventListener("change", renderList);
    sortSel.addEventListener("change", renderList);
    search.addEventListener("input", renderList);
    renderList();

    backdrop.appendChild(modal);
    doc.body.appendChild(backdrop);
    return backdrop;
}

function buildPlaybarItems(
    doc: Document,
    data: any,
    stats: ReturnType<typeof progress>,
    hasLastPlayed: boolean,
    onOpenModal: () => void
): { lastEl?: HTMLElement; achEl?: HTMLElement } {
    const fallbackIso = stats.items[0]?.earned ? new Date(stats.items[0].stamp).toISOString() : "";
    const lastStr = !hasLastPlayed ? formatLastSession(data.lastActivity || fallbackIso, Date.now(), locale, L.today, L.yesterday) : "";
    let lastEl: HTMLElement | undefined;
    let achEl: HTMLElement | undefined;

    if (lastStr) {
        lastEl = el(doc, "div", "la-playbar la-playbar-before");
        lastEl.dataset.laPlaybar = "true";
        const lastStat = el(doc, "div", "la-stat");
        const body = el(doc, "div", "la-stat-body");
        body.appendChild(el(doc, "div", "la-stat-label", L.lastSession));
        body.appendChild(el(doc, "div", "la-stat-value", lastStr));
        lastStat.appendChild(body);
        lastEl.appendChild(lastStat);
    }

    if (stats.total > 0) {
        achEl = el(doc, "div", "la-playbar la-playbar-after");
        achEl.dataset.laPlaybar = "true";
        const achStat = el(doc, "div", "la-stat la-stat-clickable");
        achStat.addEventListener("click", onOpenModal);

        const ribbonWrap = el(doc, "span", "la-ribbon" + (stats.completed ? " la-ribbon-perfect" : ""));
        ribbonWrap.appendChild(createRibbonSvg(doc, stats.completed));
        achStat.appendChild(ribbonWrap);

        const body = el(doc, "div", "la-stat-body");
        body.appendChild(el(doc, "div", "la-stat-label", L.achievements));
        const row = el(doc, "div", "la-stat-row");
        row.appendChild(el(doc, "span", "la-stat-value", `${stats.count}/${stats.total}`));
        const track = el(doc, "div", "la-stat-bar");
        const fill = el(doc, "div", "la-stat-fill");
        fill.style.width = `${stats.percentage}%`;
        track.appendChild(fill);
        row.appendChild(track);
        body.appendChild(row);

        achStat.appendChild(body);
        achEl.appendChild(achStat);
    }

    return { lastEl, achEl };
}

function buildSidebar(
    doc: Document,
    stats: ReturnType<typeof progress>,
    previousCount: number | undefined,
    onOpenModal: () => void
): HTMLElement | undefined {
    if (stats.total === 0) return undefined;

    const section = el(doc, "section", "la-sidebar-section");
    section.dataset.laSidebar = "true";

    const heading = el(doc, "div", "la-section-heading");
    heading.appendChild(el(doc, "span", "", L.achievements));
    section.appendChild(heading);

    if (previousCount != null && stats.count > previousCount) {
        const notice = el(doc, "div", "la-notice", `${L.newAchievements} · +${stats.count - previousCount}`);
        notice.setAttribute("role", "status");
        section.appendChild(notice);
        setTimeout(() => notice.remove(), 8500);
    }

    const card = el(doc, "div", "la-ach-card");
    card.addEventListener("click", onOpenModal);

    const cardHead = el(doc, "div", "la-ach-card-head");
    const summary = el(doc, "div", "la-ach-summary");
    summary.appendChild(el(doc, "strong", "", stats.completed ? L.allEarned(stats.total) : L.partialEarned(stats.count, stats.total)));
    summary.appendChild(el(doc, "span", "", ` (${stats.percentage}%)`));
    cardHead.appendChild(summary);

    const barRow = el(doc, "div", "la-ach-bar-row");
    const ribbonWrap = el(doc, "span", "la-ribbon" + (stats.completed ? " la-ribbon-perfect" : ""));
    ribbonWrap.appendChild(createRibbonSvg(doc, stats.completed));
    barRow.appendChild(ribbonWrap);

    const track = el(doc, "div", "la-ach-bar-track");
    const fill = el(doc, "div", "la-ach-bar-fill" + (stats.completed ? " la-ach-bar-fill-perfect" : ""));
    fill.style.width = `${stats.percentage}%`;
    track.appendChild(fill);
    barRow.appendChild(track);
    cardHead.appendChild(barRow);
    card.appendChild(cardHead);

    const cardBody = el(doc, "div", "la-ach-card-body");
    const unlocked = stats.items.filter(i => i.earned);
    const featured = unlocked[0];
    if (featured) {
        const feat = el(doc, "div", "la-featured");
        feat.appendChild(createAchievementIcon(doc, featured, stats.completed));
        const text = el(doc, "div", "la-featured-text");
        text.appendChild(el(doc, "div", "la-featured-name", featured.hidden ? L.secret : featured.name));
        if (!featured.hidden && featured.description) {
            text.appendChild(el(doc, "div", "la-featured-desc", featured.description));
        }
        feat.appendChild(text);
        cardBody.appendChild(feat);
    }

    const stripSource = unlocked.length > 1 ? unlocked.slice(1) : (unlocked.length === 0 ? stats.items : []);
    if (stripSource.length > 0) {
        const strip = el(doc, "div", "la-icon-strip");
        const maxIcons = stripSource.length > 6 ? 5 : stripSource.length;
        for (const item of stripSource.slice(0, maxIcons)) {
            const tile = createAchievementIcon(doc, item, stats.completed);
            tile.title = item.hidden ? L.secret : [item.name, item.description].filter(Boolean).join(" — ");
            strip.appendChild(tile);
        }
        const remaining = stats.total - (featured ? 1 : 0) - maxIcons;
        if (remaining > 0) {
            strip.appendChild(el(doc, "div", "la-more-tile", `+${remaining}`));
        }
        cardBody.appendChild(strip);
    }

    cardBody.appendChild(el(doc, "div", "la-ach-footer", L.viewAll));
    card.appendChild(cardBody);
    section.appendChild(card);
    return section;
}

function buildMainColumn(
    doc: Document,
    data: any,
    stats: ReturnType<typeof progress>,
    aboutExpanded: boolean,
    activityLimit: number,
    onToggleAbout: (expanded: boolean) => void,
    onLoadMore: () => void,
    onOpenModal: () => void
): HTMLElement | undefined {
    const description = (data.description || "").replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").trim();
    const metaFields: [string, string][] = [
        [L.developer, data.developers],
        [L.publisher, data.publishers],
        [L.genres, data.genres],
        [L.release, data.releaseDate ? data.releaseDate.slice(0, 10) : ""]
    ].filter((pair): pair is [string, string] => Boolean(pair[1]));

    const hasAbout = Boolean(description || metaFields.length);
    const hasActivity = stats.total > 0;
    if (!hasAbout && !hasActivity) return undefined;

    const root = el(doc, "div", "la-main-column");
    root.dataset.laRoot = "true";

    if (hasAbout) {
        const about = el(doc, "section", "la-about-card");
        const head = el(doc, "div", "la-about-header");
        head.appendChild(el(doc, "div", "la-about-title", L.about));
        const toggle = el(doc, "button", "la-about-toggle", aboutExpanded ? `${L.showLess} ▴` : `${L.showMore} ▾`);
        toggle.type = "button";
        head.appendChild(toggle);
        about.appendChild(head);

        const bodyWrap = el(doc, "div");
        const drawAbout = (open: boolean) => {
            bodyWrap.textContent = "";
            toggle.textContent = open ? `${L.showLess} ▴` : `${L.showMore} ▾`;
            if (!open) {
                if (description) bodyWrap.appendChild(el(doc, "div", "la-about-preview", description));
                return;
            }
            if (description) bodyWrap.appendChild(el(doc, "div", "la-about-full", description));
            if (metaFields.length) {
                const grid = el(doc, "div", "la-about-meta");
                for (const [label, value] of metaFields) {
                    const cell = el(doc, "div");
                    cell.appendChild(el(doc, "div", "la-meta-label", label));
                    cell.appendChild(el(doc, "div", "la-meta-val", value));
                    grid.appendChild(cell);
                }
                bodyWrap.appendChild(grid);
            }
        };
        let isOpen = aboutExpanded;
        toggle.addEventListener("click", () => {
            isOpen = !isOpen;
            onToggleAbout(isOpen);
            drawAbout(isOpen);
        });
        drawAbout(isOpen);
        about.appendChild(bodyWrap);
        root.appendChild(about);
    }

    if (hasActivity) {
        const actHeader = el(doc, "div", "la-section-heading");
        actHeader.appendChild(el(doc, "span", "", L.activity));
        const viewAllBtn = el(doc, "button", "la-section-link", L.viewAll);
        viewAllBtn.type = "button";
        viewAllBtn.addEventListener("click", onOpenModal);
        actHeader.appendChild(viewAllBtn);
        root.appendChild(actHeader);

        const earned = stats.items.filter(i => i.earned);
        if (!earned.length) {
            root.appendChild(el(doc, "div", "la-empty-state", L.noActivity));
        } else {
            const persona = getPersonaName();
            const visible = earned.slice(0, activityLimit);
            const groups = groupActivity(visible, Date.now(), locale, L.todayCap, L.yesterdayCap);

            for (const group of groups) {
                const gEl = el(doc, "div", "la-activity-group");
                const divider = el(doc, "div", "la-date-divider");
                divider.appendChild(el(doc, "span", "la-date-text", group.label));
                divider.appendChild(el(doc, "div", "la-date-line"));
                gEl.appendChild(divider);

                const who = el(doc, "div", "la-activity-who");
                who.appendChild(el(doc, "strong", "", persona));
                who.appendChild(doc.createTextNode(" " + (group.items.length > 1 ? L.earnedMany(group.items.length) : L.earnedVerb)));
                gEl.appendChild(who);

                const list = el(doc, "div", "la-activity-list");
                for (const item of group.items) {
                    const card = el(doc, "div", "la-activity-card");
                    card.addEventListener("click", onOpenModal);
                    card.appendChild(createAchievementIcon(doc, item, stats.completed));

                    const body = el(doc, "div", "la-activity-body");
                    body.appendChild(el(doc, "div", "la-activity-name", item.hidden ? L.secret : item.name));
                    if (!item.hidden && item.description) {
                        body.appendChild(el(doc, "div", "la-activity-desc", item.description));
                    }
                    card.appendChild(body);
                    card.appendChild(el(doc, "div", "la-activity-time", formatTimeOnly(item.stamp)));
                    list.appendChild(card);
                }
                gEl.appendChild(list);
                root.appendChild(gEl);
            }

            if (earned.length > activityLimit) {
                const more = el(doc, "button", "la-load-more", L.loadMoreActivity);
                more.type = "button";
                more.addEventListener("click", onLoadMore);
                root.appendChild(more);
            }
        }
    }

    return root;
}

export default definePlugin(() => {
    let mainPanel: HTMLElement | undefined;
    let sidebarPanel: HTMLElement | undefined;
    let playbarBeforePanel: HTMLElement | undefined;
    let playbarAfterPanel: HTMLElement | undefined;
    let hostAnchor: HTMLElement | undefined;
    let modalPanel: HTMLElement | undefined;
    let modalOpen = false;
    let aboutExpanded = false;
    let activityLimit = 12;
    let key = "", last = "", due = 0, busy = false, disposed = false;
    let count: number | undefined;
    let lastData: any;
    let lastDoc: Document | undefined;
    let lastAppId = 0;
    let lastDomPlaytime = "";

    function clearInjected() {
        mainPanel?.remove();
        sidebarPanel?.remove();
        playbarBeforePanel?.remove();
        playbarAfterPanel?.remove();
        if (hostAnchor) {
            hostAnchor.classList.remove("la-anchor-host");
            delete hostAnchor.dataset.laHostAnchor;
            for (const child of Array.from(hostAnchor.children)) {
                const el = child as HTMLElement;
                if (el.dataset.laHiddenChild === "true") {
                    el.style.display = "";
                    delete el.dataset.laHiddenChild;
                }
            }
            hostAnchor = undefined;
        }
        mainPanel = undefined;
        sidebarPanel = undefined;
        playbarBeforePanel = undefined;
        playbarAfterPanel = undefined;
    }

    function clearAll() {
        clearInjected();
        modalPanel?.remove();
        modalPanel = undefined;
        modalOpen = false;
        aboutExpanded = false;
        activityLimit = 12;
        count = undefined;
        lastData = undefined;
        last = "";
        due = 0;
    }

    function showModal() {
        if (!lastDoc || !lastData) return;
        const stats = progress(lastData);
        modalOpen = true;
        modalPanel = openAchievementsModal(lastDoc, lastData, stats, lastAppId, lastDomPlaytime, () => {
            modalOpen = false;
            modalPanel = undefined;
        });
    }

    function mountView(target: HTMLElement, data: any, appId: number) {
        const doc = target.ownerDocument;
        ensureStyles(doc);
        clearInjected();

        const stats = progress(data);
        lastData = data;
        lastDoc = doc;
        lastAppId = appId;

        const playbarInfo = findPlaybarTarget(doc);
        lastDomPlaytime = playbarInfo?.domPlaytime || "";
        if (playbarInfo) {
            const { lastEl, achEl } = buildPlaybarItems(doc, data, stats, playbarInfo.hasLastPlayed, showModal);
            playbarBeforePanel = lastEl;
            playbarAfterPanel = achEl;
            if (playbarInfo.mode === "around-playtime") {
                if (lastEl) playbarInfo.anchor.before(lastEl);
                if (achEl) playbarInfo.achAnchor.after(achEl);
            } else {
                if (achEl) playbarInfo.achAnchor.after(achEl);
                if (lastEl) playbarInfo.anchor.after(lastEl);
            }
        }

        const sidebarTarget = findSidebarTarget(doc);
        sidebarPanel = buildSidebar(doc, stats, count, showModal);
        if (sidebarPanel && sidebarTarget) {
            sidebarTarget.before(sidebarPanel);
        }

        mainPanel = buildMainColumn(
            doc,
            data,
            stats,
            aboutExpanded,
            activityLimit,
            (open) => { aboutExpanded = open; },
            () => {
                activityLimit += 20;
                if (target.isConnected && lastData) mountView(target, lastData, appId);
            },
            showModal
        );

        if (mainPanel) {
            for (const child of Array.from(target.children)) {
                const childEl = child as HTMLElement;
                childEl.dataset.laHiddenChild = "true";
                childEl.style.display = "none";
            }
            target.dataset.laHostAnchor = "true";
            target.classList.add("la-anchor-host");
            hostAnchor = target;
            target.appendChild(mainPanel);
            if (sidebarPanel && !sidebarTarget) {
                mainPanel.prepend(sidebarPanel);
            }
        } else if (sidebarPanel && !sidebarTarget) {
            target.after(sidebarPanel);
        }

        if (modalOpen) {
            showModal();
        }
        count = stats.count;
        return stats;
    }

    async function update() {
        if (busy || disposed) return;
        busy = true;
        let stage = "route";
        try {
            const id = current();
            const next = id ? id.account + "/" + id.app : "";
            if (key !== next) { clearAll(); key = next; }
            if (!id) return;
            const connected = Boolean(mainPanel?.isConnected || sidebarPanel?.isConnected);
            if (connected && Date.now() < due) return;
            stage = "anchor";
            const target = findLeftAnchor();
            if (!target) { clearInjected(); status("missing-anchor"); return; }
            if (!connected && Date.now() < due) return;
            due = Date.now() + 1800;
            stage = "read";
            const raw = await backend.getLocalProgress(id.account, id.app);
            const active = current();
            if (disposed || !target.isConnected || id.app !== active?.app || id.account !== active?.account) return;
            if (!raw || raw === "error") { clearAll(); due = Date.now() + 2000; status(raw ? "backend-error" : "missing-data"); return; }
            stage = "decode-" + typeof raw;
            const encoded = typeof raw === "string" ? raw : JSON.stringify(raw);
            if (last === encoded && connected) return;
            const data = typeof raw === "string" ? JSON.parse(raw) : raw;
            stage = "render";
            const stats = mountView(target, data, id.app);
            last = encoded;
            const visible = Boolean((sidebarPanel || mainPanel)?.getClientRects().length);
            const pb = Boolean(playbarBeforePanel?.isConnected || playbarAfterPanel?.isConnected);
            status(typeof raw + "-rendered-" + stats.count + "-visible-" + visible + "-pb-" + pb);
        } catch (error) {
            clearInjected();
            due = Date.now() + 3000;
            const reason = error instanceof Error ? error.name : "unknown";
            status("error-" + reason + "-" + stage);
        } finally {
            busy = false;
        }
    }

    status("frontend-ready");
    const timer = window.setInterval(update, 650);
    void update();
    return {
        icon: <span>LA</span>,
        content: <div>{L.pluginHint}</div>,
        onDismount() {
            disposed = true;
            window.clearInterval(timer);
            clearAll();
        }
    };
});
