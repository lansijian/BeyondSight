"""Compact tables from a Balance folder made by Tools\\sim (summary.csv, waves.csv, crystals_curve.csv).

    D:\\miniconda\\python.exe Tools\\sim\\summarize.py <Evidence\\BalanceFolder> [win|core|share|wave]

 win   : win rate per strategy (rows) and number set (columns)      [default: win then core]
 core  : median core life at the end
 share : kill share bolt / piercer / frost
 wave  : per wave, for the balanced strategy: leaks, kills, duration, guard damage
All figures are [SIM]: headless scripted runs, not Player runs and not human play.
"""
import collections
import csv
import os
import sys

STRATS = ['nodeploy', 'random', 'random_norift', 'even', 'even_rift', 'even_rift_best', 'mixed', 'balanced',
          'lane_L', 'lane_M', 'lane_R', 'lane_L_rift', 'lane_M_rift', 'lane_R_rift',
          'only_bolt', 'only_bolt_rift', 'only_piercer', 'only_frost']


def load(folder):
    with open(os.path.join(folder, 'summary.csv'), encoding='utf-8') as f:
        rows = list(csv.DictReader(f))
    by = collections.defaultdict(dict)
    sets = []
    for r in rows:
        if r['set'] not in by:
            sets.append(r['set'])
        by[r['set']][r['strategy']] = r
    return by, sets


def table(by, sets, title, pick):
    print('\n' + title)
    print('%-14s ' % 'strategy' + ' '.join('%-26s' % s[:26] for s in sets))
    for st in STRATS:
        cells = [pick(by[s].get(st)) for s in sets]
        if all(c == '-' for c in cells):
            continue
        print('%-14s ' % st + ' '.join('%-26s' % c for c in cells))


def main():
    folder = sys.argv[1]
    what = sys.argv[2] if len(sys.argv) > 2 else 'win'
    by, sets = load(folder)
    if what in ('win', 'core', 'all'):
        table(by, sets, 'WIN RATE (share of 200 seeds that ended in Victory)', lambda r: '-' if r is None else '%.0f%%' % (100 * float(r['winRate'])))
        table(by, sets, 'CORE LIFE AT THE END: median (p25-p75)', lambda r: '-' if r is None else '%s (%s-%s)' % (r['coreEndMedian'], r['coreEndP25'], r['coreEndP75']))
    if what in ('share', 'all'):
        table(by, sets, 'KILL SHARE bolt / piercer / frost', lambda r: '-' if r is None else '%s / %s / %s' % tuple(
            '%.0f%%' % (100 * float(r[k])) if r[k] else '-' for k in ('killShareBolt', 'killSharePiercer', 'killShareFrost')))
        table(by, sets, 'LEAKS per run: L / M / R', lambda r: '-' if r is None else '%s / %s / %s' % (r['leakLMean'], r['leakMMean'], r['leakRMean']))
        table(by, sets, 'GUARD DAMAGE TAKEN per run', lambda r: '-' if r is None else r['guardDamageMean'])
        table(by, sets, 'RIFT redirects per run', lambda r: '-' if r is None else r['redirectsMean'])
        table(by, sets, 'CRYSTALS after wave 1 / 2 / 3 / 4 (mean over runs that got there)', lambda r: '-' if r is None else '%s / %s / %s / %s' % (
            r['crystalsAfterW1Mean'], r['crystalsAfterW2Mean'], r['crystalsAfterW3Mean'], r['crystalsAfterW4Mean']))
    if what in ('wave', 'all'):
        for s in sets:
            r = by[s].get('balanced')
            if r is None:
                continue
            print('\n%s | balanced | wave durations s: %s %s %s %s | leaks per wave: %s %s %s %s | core at wave start: %s %s %s %s | guard damage per wave: %s %s %s %s' % (
                s, r['W1DurationS'], r['W2DurationS'], r['W3DurationS'], r['W4DurationS'],
                r['W1LeaksMean'], r['W2LeaksMean'], r['W3LeaksMean'], r['W4LeaksMean'],
                r['coreAtW1StartMean'], r['coreAtW2StartMean'], r['coreAtW3StartMean'], r['coreAtW4StartMean'],
                r['W1GuardDamage'], r['W2GuardDamage'], r['W3GuardDamage'], r['W4GuardDamage']))


if __name__ == '__main__':
    main()
