export const LA_STYLES = `
[data-la-root], [data-la-root] *,
[data-la-playbar], [data-la-playbar] *,
[data-la-sidebar], [data-la-sidebar] *,
[data-la-modal], [data-la-modal] * {
    box-sizing: border-box;
}

.la-playbar {
    display: inline-flex;
    align-items: center;
    gap: 22px;
    margin-left: 22px;
    margin-right: 4px;
    flex-shrink: 0;
    font-family: "Motiva Sans", "Segoe UI", Arial, sans-serif;
    text-transform: none;
    letter-spacing: normal;
}

.la-playbar-before {
    margin-left: 20px;
    margin-right: 20px;
}

.la-playbar-after {
    margin-left: 24px;
    margin-right: auto;
}

.la-stat {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    min-height: 36px;
    color: #b8bcbf;
    user-select: none;
}

.la-stat-clickable {
    cursor: pointer;
    padding: 4px 8px;
    margin: -4px -8px;
    border-radius: 3px;
    transition: background-color 0.14s ease;
}

.la-stat-clickable:hover {
    background: rgba(255, 255, 255, 0.08);
}

.la-stat-clickable:hover .la-stat-value {
    color: #ffffff;
}

.la-stat-body {
    display: flex;
    flex-direction: column;
    gap: 2px;
    line-height: 1.2;
}

.la-stat-label {
    font-size: 11px;
    font-weight: 500;
    letter-spacing: 0.06em;
    text-transform: uppercase;
    color: #8b929a;
}

.la-stat-row {
    display: flex;
    align-items: center;
    gap: 8px;
}

.la-stat-value {
    font-size: 13px;
    font-weight: 400;
    color: #b8bcbf;
    white-space: nowrap;
}

.la-stat-bar {
    width: 68px;
    height: 5px;
    background: rgba(255, 255, 255, 0.14);
    border-radius: 3px;
    overflow: hidden;
}

.la-stat-fill {
    height: 100%;
    background: linear-gradient(90deg, #1a9fff 0%, #47bfff 100%);
    border-radius: 3px;
}

.la-ribbon {
    width: 24px;
    height: 24px;
    flex-shrink: 0;
    display: inline-flex;
    align-items: center;
    justify-content: center;
}

.la-ribbon-perfect {
    filter: drop-shadow(0 0 6px rgba(26, 159, 255, 0.72));
}

.la-sidebar-section {
    width: 100%;
    max-width: 100%;
    min-width: 0;
    margin-bottom: 18px;
    font-family: "Motiva Sans", "Segoe UI", Arial, sans-serif;
    text-transform: none;
    letter-spacing: normal;
}

.la-section-heading {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 8px;
    font-size: 12px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: #8b929a;
    margin: 0 0 8px 0;
}

.la-section-link {
    background: none;
    border: none;
    padding: 0;
    color: #8b929a;
    font-size: 12px;
    font-weight: 400;
    text-transform: none;
    letter-spacing: normal;
    cursor: pointer;
}

.la-section-link:hover {
    color: #ffffff;
    text-decoration: underline;
}

.la-ach-card {
    background: rgba(14, 20, 27, 0.34);
    border: 1px solid rgba(255, 255, 255, 0.05);
    border-radius: 2px;
    overflow: hidden;
    cursor: pointer;
    transition: background-color 0.14s ease, border-color 0.14s ease;
    text-transform: none;
    letter-spacing: normal;
}

.la-ach-card:hover {
    background: rgba(255, 255, 255, 0.07);
    border-color: rgba(102, 192, 244, 0.25);
}

.la-ach-card-head {
    background: rgba(0, 0, 0, 0.22);
    padding: 12px 14px 12px 14px;
    border-bottom: 1px solid rgba(255, 255, 255, 0.04);
}

.la-ach-card-body {
    padding: 12px 14px 10px 14px;
}

.la-ach-summary {
    font-size: 13px;
    color: #c6d4df;
    margin-bottom: 8px;
    line-height: 1.35;
}

.la-ach-summary strong {
    color: #dfe6ec;
    font-weight: 600;
}

.la-ach-summary span {
    color: #8b929a;
}

.la-ach-bar-row {
    display: flex;
    align-items: center;
    gap: 10px;
}

.la-ach-bar-track {
    flex: 1;
    height: 7px;
    background: rgba(0, 0, 0, 0.42);
    border-radius: 4px;
    overflow: hidden;
    box-shadow: inset 0 1px 2px rgba(0, 0, 0, 0.45);
}

.la-ach-bar-fill {
    height: 100%;
    background: linear-gradient(90deg, #1a9fff 0%, #47bfff 100%);
    border-radius: 4px;
    transition: width 0.25s ease;
}

.la-ach-bar-fill-perfect {
    box-shadow: 0 0 8px rgba(71, 191, 255, 0.65);
}

.la-featured {
    display: flex;
    align-items: center;
    gap: 12px;
    margin-bottom: 10px;
    min-width: 0;
}

.la-featured-text {
    min-width: 0;
    flex: 1;
}

.la-featured-name {
    font-size: 13px;
    font-weight: 600;
    color: #e4ecf2;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
}

.la-featured-desc {
    font-size: 12px;
    color: #8b929a;
    margin-top: 2px;
    display: -webkit-box;
    -webkit-line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
    line-height: 1.35;
}

.la-icon-wrap {
    position: relative;
    width: 44px;
    height: 44px;
    flex-shrink: 0;
    border-radius: 2px;
    background: rgba(14, 20, 27, 0.55);
    display: inline-flex;
    align-items: center;
    justify-content: center;
    overflow: hidden;
    border: 1px solid rgba(255, 255, 255, 0.08);
}

.la-icon-wrap-lg {
    width: 52px;
    height: 52px;
}

.la-icon-wrap img {
    width: 100%;
    height: 100%;
    object-fit: cover;
    display: block;
}

.la-icon-locked {
    filter: grayscale(100%) brightness(0.65);
    opacity: 0.78;
}

.la-icon-glow {
    border: 1.5px solid #e6b84c;
    box-shadow: 0 0 10px rgba(255, 196, 61, 0.55), inset 0 0 6px rgba(255, 214, 102, 0.35);
    animation: la-gold-pulse 3.2s ease-in-out infinite;
}

@keyframes la-gold-pulse {
    0%, 100% { box-shadow: 0 0 8px rgba(255, 196, 61, 0.48), inset 0 0 5px rgba(255, 214, 102, 0.3); }
    50% { box-shadow: 0 0 14px rgba(255, 210, 90, 0.8), inset 0 0 8px rgba(255, 224, 128, 0.45); }
}

.la-icon-strip {
    display: flex;
    align-items: center;
    gap: 6px;
    flex-wrap: nowrap;
}

.la-more-tile {
    width: 44px;
    height: 44px;
    flex-shrink: 0;
    border-radius: 2px;
    background: rgba(255, 255, 255, 0.06);
    border: 1px solid rgba(255, 255, 255, 0.1);
    color: #dfe6ec;
    font-size: 13px;
    font-weight: 700;
    display: inline-flex;
    align-items: center;
    justify-content: center;
}

.la-ach-card:hover .la-more-tile {
    background: rgba(102, 192, 244, 0.2);
    color: #ffffff;
}

.la-ach-footer {
    margin-top: 10px;
    text-align: right;
    font-size: 12px;
    color: #8b929a;
}

.la-ach-card:hover .la-ach-footer {
    color: #dfe6ec;
}

.la-notice {
    margin-bottom: 10px;
    padding: 8px 12px;
    border-radius: 2px;
    background: rgba(164, 217, 87, 0.14);
    border-left: 3px solid #a4d957;
    color: #c8f08a;
    font-size: 13px;
    font-weight: 500;
}

.la-anchor-host {
    display: block !important;
    background: transparent !important;
    border: none !important;
    box-shadow: none !important;
    padding: 0 !important;
    min-height: 0 !important;
    height: auto !important;
    max-height: none !important;
    overflow: visible !important;
    align-self: flex-start !important;
    font-size: 0 !important;
    line-height: 0 !important;
}

.la-main-column {
    display: flow-root;
    width: auto;
    max-width: 100%;
    min-width: 0;
    font-family: "Motiva Sans", "Segoe UI", Arial, sans-serif;
    font-size: 13px;
    line-height: 1.4;
    text-align: left;
    text-transform: none;
    letter-spacing: normal;
}

.la-about-card {
    background: rgba(14, 20, 27, 0.32);
    border: 1px solid rgba(255, 255, 255, 0.05);
    border-radius: 2px;
    padding: 12px 16px;
    margin-bottom: 18px;
}

.la-about-header {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
}

.la-about-title {
    font-size: 12px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: #8b929a;
}

.la-about-toggle {
    background: rgba(255, 255, 255, 0.06);
    border: 1px solid rgba(255, 255, 255, 0.09);
    border-radius: 2px;
    color: #c6d4df;
    font-size: 12px;
    padding: 4px 10px;
    cursor: pointer;
    display: inline-flex;
    align-items: center;
    gap: 6px;
    transition: background 0.14s ease, color 0.14s ease;
}

.la-about-toggle:hover {
    background: rgba(255, 255, 255, 0.14);
    color: #ffffff;
}

.la-about-preview {
    margin-top: 8px;
    font-size: 13px;
    color: #aeb8c2;
    line-height: 1.48;
    display: -webkit-box;
    -webkit-line-clamp: 2;
    -webkit-box-orient: vertical;
    overflow: hidden;
}

.la-about-full {
    margin-top: 10px;
    font-size: 13px;
    color: #c6d4df;
    line-height: 1.55;
    white-space: normal;
}

.la-about-meta {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
    gap: 8px 16px;
    margin-top: 12px;
    padding-top: 10px;
    border-top: 1px solid rgba(255, 255, 255, 0.07);
    font-size: 12px;
}

.la-meta-label {
    color: #7c8794;
    text-transform: uppercase;
    font-size: 11px;
    letter-spacing: 0.04em;
}

.la-meta-val {
    color: #d7e2ec;
    margin-top: 2px;
}

.la-activity-group {
    margin-bottom: 18px;
}

.la-date-divider {
    display: flex;
    align-items: center;
    gap: 10px;
    margin-bottom: 10px;
}

.la-date-text {
    font-size: 11px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: #8b929a;
    white-space: nowrap;
}

.la-date-line {
    flex: 1;
    height: 1px;
    background: rgba(255, 255, 255, 0.09);
}

.la-activity-who {
    font-size: 13px;
    color: #9ba5b0;
    margin-bottom: 8px;
}

.la-activity-who strong {
    color: #e4ecf2;
    font-weight: 600;
}

.la-activity-list {
    display: flex;
    flex-direction: column;
    gap: 8px;
}

.la-activity-card {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 10px 14px;
    background: rgba(14, 20, 27, 0.36);
    border: 1px solid rgba(255, 255, 255, 0.05);
    border-radius: 2px;
    cursor: pointer;
    transition: background-color 0.14s ease, border-color 0.14s ease;
    min-width: 0;
}

.la-activity-card:hover {
    background: rgba(255, 255, 255, 0.07);
    border-color: rgba(102, 192, 244, 0.25);
}

.la-activity-body {
    flex: 1;
    min-width: 0;
}

.la-activity-name {
    font-size: 14px;
    font-weight: 600;
    color: #ffffff;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
}

.la-activity-desc {
    font-size: 12px;
    color: #9aa5b1;
    margin-top: 2px;
    line-height: 1.38;
}

.la-activity-time {
    font-size: 11px;
    color: #7c8794;
    white-space: nowrap;
    flex-shrink: 0;
}

.la-load-more {
    width: 100%;
    padding: 9px 14px;
    background: rgba(255, 255, 255, 0.05);
    border: 1px solid rgba(255, 255, 255, 0.07);
    border-radius: 2px;
    color: #c6d4df;
    font-size: 13px;
    cursor: pointer;
    transition: background 0.14s ease, color 0.14s ease;
}

.la-load-more:hover {
    background: rgba(255, 255, 255, 0.11);
    color: #ffffff;
}

.la-modal-backdrop {
    position: fixed;
    inset: 0;
    z-index: 99999;
    background: rgba(8, 12, 18, 0.78);
    backdrop-filter: blur(4px);
    display: flex;
    align-items: center;
    justify-content: center;
    padding: 28px;
    font-family: "Motiva Sans", "Segoe UI", Arial, sans-serif;
}

.la-modal {
    position: relative;
    width: min(920px, 94vw);
    max-height: 86vh;
    background: #1b222c;
    border: 1px solid rgba(255, 255, 255, 0.1);
    border-radius: 3px;
    box-shadow: 0 24px 64px rgba(0, 0, 0, 0.65);
    display: flex;
    flex-direction: column;
    overflow: hidden;
    color: #c6d4df;
}

.la-modal-close {
    position: absolute;
    top: 12px;
    right: 12px;
    z-index: 2;
    width: 34px;
    height: 34px;
    border-radius: 50%;
    border: none;
    background: rgba(20, 26, 35, 0.82);
    color: #c6d4df;
    font-size: 20px;
    line-height: 1;
    cursor: pointer;
    display: inline-flex;
    align-items: center;
    justify-content: center;
    transition: background 0.14s ease, color 0.14s ease;
}

.la-modal-close:hover {
    background: rgba(255, 255, 255, 0.18);
    color: #ffffff;
}

.la-modal-hero {
    position: relative;
    padding: 22px 24px 18px 24px;
    background: linear-gradient(135deg, #213042 0%, #17202b 65%, #131922 100%);
    border-bottom: 1px solid rgba(255, 255, 255, 0.07);
    display: flex;
    gap: 18px;
    align-items: center;
}

.la-modal-cover {
    width: 96px;
    height: 136px;
    flex-shrink: 0;
    border-radius: 2px;
    overflow: hidden;
    background: #10161f;
    border: 1px solid rgba(255, 255, 255, 0.1);
    display: flex;
    align-items: center;
    justify-content: center;
    box-shadow: 0 8px 22px rgba(0, 0, 0, 0.45);
}

.la-modal-cover img {
    width: 100%;
    height: 100%;
    object-fit: cover;
    display: block;
}

.la-modal-monogram {
    font-size: 28px;
    font-weight: 700;
    color: #66c0f4;
    letter-spacing: 0.04em;
}

.la-modal-head-info {
    flex: 1;
    min-width: 0;
    padding-right: 32px;
}

.la-modal-title {
    margin: 0;
    font-size: 24px;
    font-weight: 700;
    color: #ffffff;
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
}

.la-modal-sub {
    margin-top: 4px;
    font-size: 13px;
    color: #9ba7b4;
}

.la-modal-banner {
    margin-top: 14px;
    padding: 12px 14px;
    border-radius: 2px;
    background: linear-gradient(90deg, rgba(24, 38, 56, 0.92) 0%, rgba(35, 55, 79, 0.85) 100%);
    border: 1px solid rgba(102, 192, 244, 0.18);
}

.la-modal-banner-top {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
    margin-bottom: 8px;
}

.la-modal-banner-left {
    display: flex;
    align-items: center;
    gap: 10px;
    font-size: 14px;
    font-weight: 600;
    color: #ffffff;
}

.la-modal-banner-left span {
    font-weight: 400;
    color: #9bb0c4;
}

.la-modal-rare-tag {
    font-size: 13px;
    font-weight: 600;
    color: #f3c85c;
    white-space: nowrap;
}

.la-modal-controls {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px;
    flex-wrap: wrap;
    padding: 12px 24px;
    background: #171d25;
    border-bottom: 1px solid rgba(255, 255, 255, 0.06);
}

.la-modal-controls-group {
    display: flex;
    align-items: center;
    gap: 10px;
    flex-wrap: wrap;
}

.la-select, .la-search {
    background: #232c37;
    border: 1px solid rgba(255, 255, 255, 0.12);
    border-radius: 2px;
    color: #e4ecf2;
    font-size: 13px;
    padding: 6px 10px;
    outline: none;
}

.la-select:focus, .la-search:focus {
    border-color: #66c0f4;
}

.la-search {
    width: 220px;
}

.la-modal-body {
    flex: 1;
    overflow-y: auto;
    padding: 16px 24px 24px 24px;
    background: #161c24;
}

.la-modal-group-title {
    font-size: 12px;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: #8b929a;
    margin: 4px 0 10px 0;
}

.la-modal-group-title-spaced {
    margin-top: 22px;
}

.la-modal-row {
    display: flex;
    align-items: center;
    gap: 14px;
    padding: 10px 12px;
    border-bottom: 1px solid rgba(255, 255, 255, 0.06);
    background: rgba(255, 255, 255, 0.015);
}

.la-modal-row:hover {
    background: rgba(255, 255, 255, 0.04);
}

.la-modal-row-body {
    flex: 1;
    min-width: 0;
}

.la-modal-row-name {
    font-size: 14px;
    font-weight: 600;
    color: #ffffff;
}

.la-modal-row-name-locked {
    color: #9ba5b0;
}

.la-modal-row-desc {
    font-size: 12px;
    color: #9aa5b1;
    margin-top: 2px;
    line-height: 1.4;
}

.la-modal-row-prog {
    display: flex;
    align-items: center;
    gap: 8px;
    margin-top: 6px;
}

.la-modal-row-prog-track {
    width: 140px;
    height: 5px;
    background: rgba(255, 255, 255, 0.12);
    border-radius: 3px;
    overflow: hidden;
}

.la-modal-row-prog-fill {
    height: 100%;
    background: #47bfff;
    border-radius: 3px;
}

.la-modal-row-prog-label {
    font-size: 11px;
    color: #8b929a;
}

.la-modal-row-right {
    text-align: right;
    flex-shrink: 0;
    font-size: 12px;
    color: #8b929a;
    white-space: nowrap;
}

.la-modal-row-rare {
    font-size: 11px;
    color: #e6b84c;
    margin-top: 2px;
}

.la-empty-state {
    padding: 28px 12px;
    text-align: center;
    color: #8b929a;
    font-size: 13px;
}
`;
