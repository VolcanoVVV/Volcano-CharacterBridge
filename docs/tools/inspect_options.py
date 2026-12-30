"""Summarize authoring or batch-proof evidence before asking about options. No writes or script execution."""
from argparse import ArgumentParser
import json
from pathlib import Path
import re


def get(directory, name, optional=False):
    path = directory / name
    if optional and not path.exists():
        return None
    if not path.is_file() or path.is_symlink() or path.resolve() != path:
        raise ValueError(f'无法读取普通输入文件 {name}')
    data = json.loads(path.read_text(encoding='utf-8-sig'))
    if not isinstance(data, dict):
        raise ValueError(f'{name} 根节点应当是对象')
    return data


def check_id(value):
    if not isinstance(value, str) or not re.fullmatch('[A-Za-z][A-Za-z0-9]{1,29}', value):
        raise ValueError('找不到可用的角色 ID，请检查输入版本')
    return value


def enabled(value):
    return '是' if value is True else '否' if value is False else '未记录'


def indices(values):
    return {v for v in values if type(v) is int and v >= 0}


def display_tag(value):
    if not value:
        return '未声明'
    return value if re.fullmatch(r'[A-Za-z0-9_.-]{1,80}', value) else '手动核对原文'


def authoring(directory):
    mapping = get(directory, 'Mapping.json')
    role = check_id(mapping.get('id'))
    scan = get(directory, 'Inspection.json', optional=True)
    plan = get(directory, 'PerformancePlan.json', optional=True)
    bones, morphs = mapping.get('bones') or {}, mapping.get('morphs') or {}
    if not isinstance(bones, dict) or not isinstance(morphs, dict):
        raise ValueError('Mapping 格式不匹配，人工复核原始版本')
    assigned = indices(bones.values())
    lines = [f'制作输入 · {role}。仅列出候选，未验证角色成品。',
             f'骨架映射有 {len(bones)} 个条目，{len(assigned)} 个不同的非负索引。检查 52 个驱动语义和权重。',
             f'私有着色选项 {enabled(mapping.get("privateShaders"))}，表演选项 {enabled(mapping.get("performance"))}。']
    if ('spine_03' in bones and bones['spine_03'] is None and
            len(indices([bones.get('spine_01'), bones.get('spine_05')])) == 2):
        lines.append('spine_03 留空，核对上下节插值条件。仅这一项留空时 51 个源索引也可能合规。')
    if len(assigned) < sum(type(v) is int and v >= 0 for v in bones.values()):
        lines.append('发现重复的源骨索引，先消解映射冲突。')
    keys = ('L_blink_pose', 'R_blink_pose', 'jaw_open_pose', 'mouth_i', 'mouth_u', 'mouth_e', 'mouth_o')
    mapped = {k: morphs[k] for k in keys if isinstance(morphs.get(k), str) and morphs[k].strip()}
    if scan is not None:
        vertices = set(scan.get('vertexMorphs') or [])
        matches = [k for k, value in mapped.items() if value in vertices]
        lines.append(f'扫描到 {len(scan.get("materials") or [])} 个材料条目、{len(vertices)} 个不同的顶点形态名。')
        lines.append('映射名命中顶点形态 ' + ('、'.join(matches) or '无') + '。重名、组合形态和实际顶点位移需复查。')
        semantics = scan.get('semantics')
        if isinstance(semantics, dict):
            lines.append(f'语义扫描报错 {len(semantics.get("errors") or [])} 项，歧义 {len(semantics.get("ambiguous") or {})} 项。'
                         f'扫描中的有效眼骨候选索引 {len(indices(semantics.get("activeEyes") or []))} 个。')
        else:
            lines.append('这份 Inspection 没有当前语义检查记录。旧快照不可视作通过。')
    else:
        lines.append('缺 Inspection.json，无法核对映射是否命中源形态。')
    lids = [mapped.get(k) for k in keys[:2]]
    if all(lids) and lids[0] == lids[1]:
        lines.append('左右闭眼共用同一个输入名。先查拆分和左右眼睑是否独立，不能据此承诺单眼动作。')
    elif not all(lids):
        lines.append('映射未给齐左右闭眼名，检查骨驱动、表演计划或是否需要补制。')
    if plan is not None:
        lines.append(f'表演计划中眼骨候选索引 {len(indices(plan.get("eyes") or []))} 个，'
                     f'物理标记 {enabled(plan.get("physics"))}，发射器条目 {len(plan.get("emitters") or [])} 个。'
                     '检查同批次、眼骨权重、刚体和实际启用条件。')
    else:
        lines.append('无 PerformancePlan.json。按角色制作路线复查表演来源。')
    lines.append('下一步核对角色来源、权重、眼睑、方向形态、贴图、画风版本和实际需要。不要凭映射推测雨水。')
    return lines


def evidence(directory):
    profile, validation, render = (get(directory, f'{name}.json') for name in ('profile', 'validation', 'render'))
    role = check_id(profile.get('id'))
    if validation.get('role') != role or render.get('id') != role:
        raise ValueError('三份报告角色不同。禁止混用结果')
    tags = {}
    for entry in render.get('tags') or []:
        key, sep, value = entry.partition('=')
        if sep:
            if key in tags and tags[key] != value:
                raise ValueError(f'同一渲染标记有多个值，请检查 {role} 报告')
            tags[key] = value
    lines = [f'回读报告 · {role}。通过标记 {enabled(validation.get("passed"))}。仅适用于这一批次，不代表实机。',
             '渲染标记 ' + '，'.join(f'{k}={display_tag(tags.get(k))}' for k in
                                      ('CBGameShader', 'CBComposite', 'CBLightModule', 'CBRainModule')) + '。',
             f'材料槽 {len(render.get("slots") or [])}，次级节点 {len(profile.get("secondary") or [])}。']
    active = {x.get('key') for x in validation.get('expressions') or [] if isinstance(x, dict)}
    missing = set(validation.get('unavailable') or [])
    pair = {'closeL', 'closeR'}
    lids = pair <= active and not pair & missing
    lines.append(f'Profile 眨眼键 {len(profile.get("blinkKeys") or [])} 个，'
                 f'表情回读同时列出 closeL、closeR 且未列为缺项 {enabled(lids)}。')
    lines.append('报告缺项 ' + ('、'.join(display_tag(key) for key in sorted(missing)) or '无记录') + '。')
    if not lids:
        lines.append('先复核闭眼来源和映射，询问是否需要补制或接受降级。')
    lines.append('空标记不能证明功能关闭。即便标记非空，也需回查配方和实际材料响应。')
    return lines


def main():
    parser = ArgumentParser(description=__doc__)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument('--project', type=Path, help='directory containing Mapping.json')
    group.add_argument('--proof', type=Path, help='single-role directory containing profile/render/validation.json')
    args = parser.parse_args()
    if args.project:
        lines = authoring(args.project.resolve(strict=True))
    else:
        lines = evidence(args.proof.resolve(strict=True))
    for line in lines:
        print('- ' + line)
    print('结合 docs/roles/AI.md 暂列未决定的问题，区分能直接用、缺输入与仍需验证。确认选择后再实施。')


if __name__ == '__main__':
    try:
        main()
    except (OSError, TypeError, ValueError, AttributeError) as exc:
        raise SystemExit(f'无法自动核对，请人工检查。{exc}') from exc
