import { t } from '../shared/i18n';
import { escapeHtml } from './html';

/** 新生命团队官网 */
export const NEWLIFE_WEBSITE = 'https://newlifex.com';

/** 项目仓库与问题入口 */
export const PROJECT_HOME = 'https://github.com/NewLifeX/NewLife.AI';

/** 带标题的 GitHub 新建 issue 链接 */
export function newIssueUrl(title: string): string {
  return `${PROJECT_HOME}/issues/new?title=${encodeURIComponent(title)}`;
}

/** 页面底部：反馈入口与新生命团队介绍 */
export function renderHelpFooter(issueTitle: string): string {
  const team = `<a href="${NEWLIFE_WEBSITE}" target="_blank" rel="noreferrer">${escapeHtml(t('新生命团队', 'NewLife team'))}</a>`;
  return `<footer class="footer muted small">
  <div>NewLife AI Provider · <a href="${newIssueUrl(issueTitle)}" target="_blank" rel="noreferrer">${escapeHtml(
    t('反馈问题', 'Report an issue')
  )}</a> · <a href="${PROJECT_HOME}" target="_blank" rel="noreferrer">GitHub</a></div>
  <div>${team}${escapeHtml(t('：开源 .NET 基础组件与 AI 应用。', ': open-source .NET components and AI apps.'))} <a href="${NEWLIFE_WEBSITE}" target="_blank" rel="noreferrer">newlifex.com</a></div>
</footer>`;
}
