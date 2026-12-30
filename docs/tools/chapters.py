"""Ordered table of contents shared by the offline reader and integrity tests."""

# Stable URL slug, short label, Markdown source under docs/, audience.
CHAPTERS = (
    ('home', '从这里开始', 'README.md', 'human'),
    ('architecture', '模块界限', 'architecture/界限.md', 'human'),
    ('coupling', '模块耦合审计', 'architecture/耦合审计.md', 'human'),
    ('change', '变更与回退卡', 'architecture/变更卡.md', 'human'),
    ('roles', '制作第一个角色', 'roles/README.md', 'human'),
    ('options', '角色制作卡', 'roles/制作卡.md', 'human'),
    ('cases', '模型案例图谱', 'roles/案例.md', 'human'),
    ('shaders', '开发独立画风', 'shaders/README.md', 'human'),
    ('runtime', '客户端与服务端', 'runtime/README.md', 'human'),
    ('qa', '验收与交付', 'qa/README.md', 'human'),
    ('index', '原始资料索引', 'reference/README.md', 'human'),
    ('workspace', '作者工作区', 'reference/工作区.md', 'human'),
    ('ai', '接手与分流', 'AI.md', 'ai'),
    ('architecture-ai', '改动与评审', 'architecture/AI.md', 'ai'),
    ('roles-ai', '选配与制作', 'roles/AI.md', 'ai'),
    ('shaders-ai', '画风与隔离', 'shaders/AI.md', 'ai'),
    ('runtime-ai', '运行时取证', 'runtime/AI.md', 'ai'),
    ('qa-ai', '验收与交付', 'qa/AI.md', 'ai'),
    ('index-ai', '资料与归档', 'reference/AI.md', 'ai'),
)
SKILLS = tuple('characterbridge-' + name for name in (
    'maintainer', 'role-author', 'shader-author', 'release-audit',
))
