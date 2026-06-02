# Approach demand

Key each observed movement by turn direction **and target edge**. Preserve distinct destinations per source lane so two turns in the same direction do not collapse. The system reads live center connectors.

`ApproachDemandAnalyzer` reduces collected movement keys to dedicated, mixed and unmet turns. Ambiguity and mixed-lane counts explain a skip. Keep ECS traversal outside the reducer.

`ApproachDemandFormatter` orders lane and movement summaries and uses the caller's entity formatter. Diagnose both target edges and movement categories.
