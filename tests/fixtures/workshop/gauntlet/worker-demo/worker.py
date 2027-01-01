import json
import sys


def process_batch(jobs):
    return [{"job": job, "status": "processed"} for job in jobs]


if __name__ == "__main__":
    sample = sys.argv[1:] or ["job-1", "job-2"]
    print(json.dumps({"archetype": "worker-demo", "results": process_batch(sample)}))
