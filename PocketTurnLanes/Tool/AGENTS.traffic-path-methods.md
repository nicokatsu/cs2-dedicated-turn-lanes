# Traffic path methods

Sanitize generated repair methods to Road, Track and Bicycle and check both endpoints' capabilities. Preservation paths may retain the original method bits. Unknown track type is compatible when a more specific type cannot be established.

New road branches may carry shared Bicycle. Preserve Track only on a proven straight or restored shared tram layer whose endpoints support it. Keep generated branches from inventing tram turns.

`SupportsRoadPath` includes buses. Distinguish a road-capable endpoint from one that allows personal cars. Preserve existing road bits for restricted endpoints and enforce access when constructing a new branch or center rewrite.
