export function selection(path, steamId) {
    const match = /^\/library\/app\/(-?\d{1,10})\/?$/.exec(path || "");
    if (!match || !/^\d{17}$/.test(steamId || "")) return null;
    const raw = Number(match[1]);
    const account = Number(BigInt(steamId) - 76561197960265728n);
    if (raw < -2147483648 || raw > 4294967295 || account < 1 || account > 4294967295) return null;
    const app = raw >>> 0;
    return app >= 2147483648 ? { app, account } : null;
}

export function isRare(item) {
    return typeof item?.percent === "number" && Number.isFinite(item.percent) && item.percent > 0 && item.percent <= 10;
}

export function isHighlighted(item, completedAll) {
    return Boolean(item?.earned) && (Boolean(completedAll) || isRare(item));
}

export function progress(data) {
    const items = (Array.isArray(data?.achievements) ? data.achievements : []).map(item => {
        const stamp = Date.parse(item.unlocked);
        const earned = Number.isFinite(stamp) && stamp > 0;
        return { ...item, earned, stamp: earned ? stamp : 0 };
    }).sort((a, b) => b.stamp - a.stamp);
    const total = items.length;
    const count = items.filter(i => i.earned).length;
    const completed = total > 0 && count === total;
    const rareCount = items.filter(i => i.earned && isRare(i)).length;
    const percentage = total ? Math.min(completed ? 100 : 99, Math.ceil(count * 100 / total)) : 0;
    return { items, count, total, completed, rareCount, percentage };
}

export function iconUrl(value) {
    try {
        const url = new URL(value);
        if (url.protocol === "https:" && !url.username && !url.password && !url.port &&
            /(^|\.)(xboxlive\.com|steamstatic\.com|steamusercontent\.com|akamaihd\.net|epicgames\.com|retroachievements\.org|exophase\.com|exophase\.net|playstation\.com|playstation\.net|gog-statics\.com|gog\.com|trueachievements\.com|steamgriddb\.com)$/.test(url.hostname)) return url.href;
    } catch {}
    return "";
}

export function formatPlaytime(seconds, locale, hoursLabel, minutesLabel) {
    if (typeof seconds !== "number" || !Number.isFinite(seconds) || seconds <= 0) return "";
    const minutes = Math.floor(seconds / 60);
    if (minutes < 60) return minutes + " " + minutesLabel;
    const hours = seconds / 3600;
    const formatted = new Intl.NumberFormat(locale, { minimumFractionDigits: 1, maximumFractionDigits: 1 }).format(hours);
    return formatted + " " + hoursLabel;
}

function dayStamp(date) {
    return new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
}

export function formatDayLabel(stamp, nowMs, locale, todayLabel, yesterdayLabel) {
    const date = new Date(stamp);
    const now = new Date(nowMs);
    const diffDays = Math.round((dayStamp(now) - dayStamp(date)) / 86400000);
    if (diffDays === 0) return todayLabel;
    if (diffDays === 1) return yesterdayLabel;
    const sameYear = date.getFullYear() === now.getFullYear();
    return new Intl.DateTimeFormat(locale, sameYear
        ? { day: "numeric", month: "long" }
        : { day: "numeric", month: "long", year: "numeric" }).format(date);
}

export function formatLastSession(isoDate, nowMs, locale, todayLabel, yesterdayLabel) {
    const stamp = Date.parse(isoDate || "");
    if (!Number.isFinite(stamp) || stamp <= 0) return "";
    const date = new Date(stamp);
    const now = new Date(nowMs);
    const diffDays = Math.round((dayStamp(now) - dayStamp(date)) / 86400000);
    if (diffDays === 0) return todayLabel;
    if (diffDays === 1) return yesterdayLabel;
    const sameYear = date.getFullYear() === now.getFullYear();
    return new Intl.DateTimeFormat(locale, sameYear
        ? { day: "numeric", month: "short" }
        : { day: "numeric", month: "short", year: "numeric" }).format(date);
}

export function groupActivity(items, nowMs, locale, todayLabel, yesterdayLabel) {
    const groups = [];
    const byKey = new Map();
    for (const item of items) {
        if (!item?.earned || !item.stamp) continue;
        const d = new Date(item.stamp);
        const key = d.getFullYear() + "-" + (d.getMonth() + 1) + "-" + d.getDate();
        let group = byKey.get(key);
        if (!group) {
            group = { key, label: formatDayLabel(item.stamp, nowMs, locale, todayLabel, yesterdayLabel), items: [] };
            byKey.set(key, group);
            groups.push(group);
        }
        group.items.push(item);
    }
    return groups;
}
