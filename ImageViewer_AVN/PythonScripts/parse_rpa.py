import pickle, zlib, json, sys


def parse_rpa(rpa_path):
    data = open(rpa_path, 'rb').read()
    offset = int(data.split(b'\n')[0].split()[1], 16)
    index = pickle.loads(zlib.decompress(data[offset:]))
    print(json.dumps({k: list(v[0][:2]) for k, v in index.items()}))


if __name__ == "__main__":
    parse_rpa(sys.argv[1])
