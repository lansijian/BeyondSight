"""Tables from a rift-study folder made by Tools\\sim (rift_study.csv, rift_pairs.csv, pair_gain.csv).

    python Tools\\sim\\rift_tables.py <Evidence\\RiftSimFolder> [study|three|brief|pairs|gain] [text the number set's name must contain]

 study : every build under every rift policy, one block per number set
 three : the brief table: no rift / sensible use / wrong use (blind use in brackets), per build and number set
 brief : Markdown, every measured column, per build and policy (pass a text to keep one number set)
 pairs : activations and redirects of each permitted pair, per build and policy
 gain  : the fire gain of each permitted pair for each build with all its guards placed (geometry, not a run)
All figures are [SIM]: headless scripted runs, not Player runs and not human play.
"""
import collections
import csv
import os
import sys

ORDER = ['none', 'blind', 'best', 'sensible', 'sensible2', 'wrong']
LABEL = {'none': 'no rift', 'blind': 'blind', 'best': 'best', 'sensible': 'sensible', 'sensible2': 'sensible2', 'wrong': 'wrong'}


def load(folder, name):
    with open(os.path.join(folder, name), encoding='utf-8') as f:
        return list(csv.DictReader(f))


def cut(value, width, default='-'):
    """A CSV cell cut to width characters; empty cells show as the default."""
    return (value[:width] if value else default).rjust(width)


def show_study(folder):
    rows = load(folder, 'rift_study.csv')
    by = collections.OrderedDict()
    for r in rows:
        by.setdefault(r['set'], []).append(r)
    for s, rs in by.items():
        print('\n== number set: %s' % s)
        print('build      policy     win    core med  mean | vs no rift: mean  better/same/worse | leaks  kills | opened redirected | redirected killed / reached core (life left) | dmg on redirected | guided shots | dmg share bolt/piercer/frost | rift energy spent / gained | crystals spent / earned / left')
        for r in rs:
            cells = [
                r['build'].ljust(10), r['riftPolicy'].ljust(10), cut(r['winRate'], 4), cut(r['coreEndMedian'], 5), cut(r['coreEndMean'], 6), '|',
                cut(r['coreVsNoRiftMean'], 11), '/'.join(cut(r[k], 3) for k in ('seedsBetter', 'seedsSame', 'seedsWorse')), '|',
                cut(r['leaksMean'], 5), cut(r['killsMean'], 6), '|', cut(r['activationsMean'], 6), cut(r['redirectsMean'], 6), '|',
                cut(r['redirectedKilled'], 6), '/', cut(r['redirectedLeaked'], 6), '(' + cut(r['lifeLeftAtRedirectMean'], 5).strip() + ')', '|',
                cut(r['dmgOnRedirectedMean'], 6), '|', cut(r['guidedShotsMean'], 5), '|',
                '/'.join(cut(r[k], 4) for k in ('dmgBoltShare', 'dmgPiercerShare', 'dmgFrostShare')), '|',
                cut(r['energySpentMean'], 4).strip() + ' / ' + cut(r['energyGainedMean'], 4).strip(), '|',
                '/'.join(cut(r[k], 5).strip() for k in ('crystalsSpentMean', 'crystalsEarnedMean', 'crystalsEndMean')),
            ]
            print(' '.join(cells))


def show_three(folder):
    rows = load(folder, 'rift_study.csv')
    by = collections.OrderedDict()
    for r in rows:
        by.setdefault((r['set'], r['build']), {})[r['riftPolicy']] = r
    sets = []
    for (s, b) in by:
        if s not in sets:
            sets.append(s)
    builds = []
    for (s, b) in by:
        if b not in builds:
            builds.append(b)
    for s in sets:
        print('\n== number set: %s' % s)
        print('build      use of the rift   core med  mean | vs none: mean (better/same/worse) | leaks | redirected killed / reached core | guided | dmg share b/p/f | crystals left')
        for b in builds:
            cell = by.get((s, b))
            if not cell:
                continue
            for pol in ['none', 'sensible', 'wrong', 'blind', 'best']:
                r = cell.get(pol)
                if r is None:
                    continue
                tag = LABEL[pol] + (' (scripted player)' if pol == 'blind' else '')
                print('%-10s %-16s %5s %6s | %9s (%3s/%3s/%3s) | %5s | %6s / %6s | %5s | %s | %5s' % (
                    b, tag, r['coreEndMedian'], r['coreEndMean'][:6], r['coreVsNoRiftMean'][:7], r['seedsBetter'], r['seedsSame'], r['seedsWorse'],
                    r['leaksMean'][:5], r['redirectedKilled'], r['redirectedLeaked'], r['guidedShotsMean'][:5],
                    '/'.join((r['dmgBoltShare'][:4], r['dmgPiercerShare'][:4], r['dmgFrostShare'][:4])), r['crystalsEndMean'][:5]))


def show_pairs(folder):
    rows = load(folder, 'rift_pairs.csv')
    by = collections.OrderedDict()
    for r in rows:
        by.setdefault((r['set'], r['build'], r['riftPolicy']), []).append(r)
    for (s, b, p), rs in by.items():
        print('%-34s %-10s %-10s ' % (s, b, p) + '  '.join('%s: opened %5s, redirected %5s (%s per opening)' % (r['pair'], r['activations'], r['redirects'], r['redirectsPerActivation'][:4]) for r in rs))


def show_gain(folder):
    rows = load(folder, 'pair_gain.csv')
    by = collections.OrderedDict()
    for r in rows:
        by.setdefault((r['set'], r['build']), []).append(r)
    for (s, b), rs in by.items():
        print('\n== %s | build %s | %s' % (s, b, rs[0]['guards']))
        print('%-6s %-10s %-22s %-22s %s' % ('pair', 'enemy', 'stay: path / damage', 'link: path / damage', 'gain'))
        for r in rs:
            print('%-6s %-10s %5s / %8s     %5s / %8s     %8s' % (r['pair'], r['enemy'], r['stayPathUnits'], r['stayDamage'], r['linkPathUnits'], r['linkDamage'], r['gain']))


def show_brief(folder, only=''):
    """One Markdown table per number set (those whose name contains `only`, or equals it when `only` starts with '='), every column of the study."""
    rows = [r for r in load(folder, 'rift_study.csv')
            if (r['set'] == only[1:] if only.startswith('=') else only in r['set'])]
    sets = []
    for r in rows:
        if r['set'] not in sets:
            sets.append(r['set'])
    builds = []
    for r in rows:
        if r['build'] not in builds:
            builds.append(r['build'])
    head = ['build', 'rift policy', 'core mean', 'core vs none (better/same/worse)', 'leaks', 'redirects per run', 'redirected killed', 'redirected reached core',
            'life left at redirect', 'damage on redirected', 'guided shots', 'energy spent', 'opened', 'crystals spent', 'crystals left',
            'damage share bolt/piercer/frost', 'damage per crystal bolt/piercer/frost', 'core lost per 100 crystals']
    for s in sets:
        print('\n### %s\n' % s)
        print('| ' + ' | '.join(head) + ' |')
        print('|' + '---|' * len(head))
        for b in builds:
            for p in ORDER:
                r = next((x for x in rows if x['build'] == b and x['riftPolicy'] == p), None)
                if r is None:
                    continue
                cells = [
                    b, p, cut(r['coreEndMean'], 7).strip(), cut(r['coreVsNoRiftMean'], 6).strip() + ' (' + '/'.join(r[k] for k in ('seedsBetter', 'seedsSame', 'seedsWorse')) + ')',
                    cut(r['leaksMean'], 6).strip(), cut(r['redirectsMean'], 6).strip(), r['redirectedKilled'], r['redirectedLeaked'],
                    cut(r['lifeLeftAtRedirectMean'], 5).strip(), cut(r['dmgOnRedirectedMean'], 7).strip(), cut(r['guidedShotsMean'], 5).strip(),
                    cut(r['energySpentMean'], 5).strip(), cut(r['activationsMean'], 5).strip(), cut(r['crystalsSpentMean'], 6).strip(), cut(r['crystalsEndMean'], 6).strip(),
                    '/'.join(cut(r[k], 4) for k in ('dmgBoltShare', 'dmgPiercerShare', 'dmgFrostShare')),
                    '/'.join(cut(r[k], 5).strip() for k in ('dmgBoltPerCrystal', 'dmgPiercerPerCrystal', 'dmgFrostPerCrystal')),
                    cut(r['coreLostPer100CrystalsSpent'], 6).strip(),
                ]
                print('| ' + ' | '.join(cells) + ' |')


def main():
    folder = sys.argv[1]
    what = sys.argv[2] if len(sys.argv) > 2 else 'study'
    only = sys.argv[3] if len(sys.argv) > 3 else ''
    if what == 'study':
        show_study(folder)
    elif what == 'three':
        show_three(folder)
    elif what == 'brief':
        show_brief(folder, only)
    elif what == 'pairs':
        show_pairs(folder)
    elif what == 'gain':
        show_gain(folder)
    else:
        print(__doc__)


if __name__ == '__main__':
    main()
