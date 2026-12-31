"""Compares the frames of the runs of the benchmark, stage by stage. Run: python report.py FOLDER   (or with --test)"""
import collections, csv, glob, json, os, re, sys


def numbers(times):
    """Frames per second on average and over the slowest hundredth, and the longest frame in ms."""
    times = sorted(times, reverse=True)
    slow = times[:max(1, len(times) // 100)]
    return dict(fps=1000 * len(times) / sum(times), low=1000 * len(slow) / sum(slow), worst=times[0], ms=sum(times) / len(times))


def stages(runs, starts):
    """runs: {variant: [[(time, ms), ...] of each run]}. starts: [(time, name)]. Gives {name: {variant: numbers}}."""
    out = {}
    for (start, name), (end, _) in zip(starts, starts[1:]):
        out[name] = {}
        for variant, all in runs.items():
            times = [ms for run in all for time, ms in run if start <= time < end]
            if times: out[name][variant] = numbers(times)
    return out


def main(folder):
    here = os.path.dirname(os.path.abspath(__file__))
    starts = [(each['t'], each['name']) for each in json.load(open(os.path.join(here, 'camera.json'), encoding='utf8'))['stages']]
    runs = collections.defaultdict(list)
    for file in sorted(glob.glob(os.path.join(folder, 'frames-*.csv'))):
        variant = re.match(r'frames-(.+)-\w+\.csv', os.path.basename(file)).group(1)
        rows = [(float(row['time']), float(row['ms'])) for row in csv.DictReader(open(file)) if row['puffs']]
        # After a pause the first frames are not those of the benchmark.
        if rows: runs[variant].append(rows)
    order = sorted(runs, key=lambda variant: (variant != 'on', variant != 'off', variant))
    print('| Stage | ' + ' | '.join(f'{variant}: fps / 1% low / longest frame' for variant in order) + ' |\n|---|' + '---|' * len(order))
    for name, of in stages(runs, starts + [(1e9, '')]).items():
        print(f'| {name} | ' + ' | '.join('{fps:.0f} / {low:.0f} / {worst:.0f} ms'.format(**of[variant]) if variant in of else '' for variant in order) + ' |')
    first, last = starts[0][0], starts[-1][0] + 60
    whole = {variant: numbers([ms for run in all for time, ms in run if first <= time <= last]) for variant, all in runs.items()}
    print('| **Whole benchmark** | ' + ' | '.join('**{fps:.0f} / {low:.0f} / {worst:.0f} ms**'.format(**whole[variant]) for variant in order) + ' |\n')
    for variant in order:
        print(f'{variant}: average fps of each run: ' + ', '.join(f'{numbers([ms for time, ms in run if first <= time <= last])["fps"]:.1f}' for run in runs[variant]))


if sys.argv[1:] == ['--test']:
    of = stages({'on': [[(0.0, 10.0)] * 99 + [(0.5, 110.0)], [(1.5, 20.0)] * 10]}, [(0, 'a'), (1, 'b'), (2, '')])
    assert round(of['a']['on']['fps'], 2) == 90.91 and round(of['a']['on']['low'], 1) == 9.1 and of['a']['on']['worst'] == 110
    assert of['b']['on']['fps'] == 50
    print('ok')
elif __name__ == '__main__':
    main(sys.argv[1])
