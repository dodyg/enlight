module internal Enlight.Core.Tree

open System
open System.Collections.Generic
open Enlight.Contracts

let private legal parent kind =
    match parent, kind with
    | None, (NodeKind.Page | NodeKind.Group)
    | Some NodeKind.Group, (NodeKind.Page | NodeKind.Group)
    | Some NodeKind.Page, NodeKind.Article
    | Some NodeKind.Article, NodeKind.Block
    | Some NodeKind.Block, NodeKind.Component -> true
    | _ -> false

let private acyclic (nodes: CourseNode array) edges =
    let incoming = Dictionary<Guid, int>()
    let outgoing = Dictionary<Guid, ResizeArray<Guid>>()
    for n in nodes do
        incoming[n.Id] <- 0
        outgoing[n.Id] <- ResizeArray()
    for n in nodes do
        for target in edges n do
            incoming[n.Id] <- incoming[n.Id] + 1
            outgoing[target].Add n.Id
    let ready = Queue<Guid>()
    for n in nodes do
        if incoming[n.Id] = 0 then ready.Enqueue n.Id
    let mutable visited = 0
    while ready.Count > 0 do
        visited <- visited + 1
        for id in outgoing[ready.Dequeue()] do
            incoming[id] <- incoming[id] - 1
            if incoming[id] = 0 then ready.Enqueue id
    visited = nodes.Length

let valid (course: CourseContent) =
    let root = course.Header.Id
    let nodes = course.Nodes
    let index = Dictionary<Guid, CourseNode>()
    let assets = HashSet<Guid>(course.Assets |> Seq.map _.Id)
    let validNode (n: CourseNode) =
        (if n.ParentId = root then legal None n.Kind
         else index.ContainsKey n.ParentId && legal (Some index[n.ParentId].Kind) n.Kind)
        && (n.Kind = NodeKind.Component) = (not (isNull n.Activity))
        && (not n.Paired || n.Kind = NodeKind.Block)
        && Array.forall index.ContainsKey n.Links
        && Array.forall index.ContainsKey n.Prerequisites
        && Array.forall assets.Contains n.AssetIds
    root <> Guid.Empty
    && not (assets.Contains Guid.Empty || assets.Contains root)
    && assets.Count = course.Assets.Length
    && Array.forall (fun (n: CourseNode) ->
        n.Id <> root && n.Id <> Guid.Empty && not (assets.Contains n.Id) && index.TryAdd(n.Id, n)) nodes
    && Array.forall validNode nodes
    && (isNull course.Assessment ||
        ((nonNull course.Assessment).Questions |> Array.forall (fun id -> index.ContainsKey id && index[id].Kind = NodeKind.Component)))
    && acyclic nodes (fun n -> if n.ParentId = root then [||] else [|n.ParentId|])
    && acyclic nodes _.Prerequisites
    && (nodes |> Array.filter (fun n -> n.Kind = NodeKind.Component)
        |> Array.groupBy _.ParentId
        |> Array.forall (fun (_, group) ->
            (group |> Array.map _.ReadingOrder |> Array.sort) = [|0 .. group.Length - 1|]))

let private descendants (nodes: CourseNode array) id =
    let ids = HashSet<Guid>([id])
    let mutable added = true
    while added do
        added <- false
        for n in nodes do
            if ids.Contains n.ParentId && ids.Add n.Id then added <- true
    ids

let private place (nodes: CourseNode array) (node: CourseNode) pos =
    let siblings = nodes |> Array.indexed |> Array.filter (fun (_, n) -> n.ParentId = node.ParentId)
    if pos < 0 || pos > siblings.Length then None
    else
        let offset =
            if pos < siblings.Length then fst siblings[pos]
            elif pos > 0 then fst siblings[pos-1] + 1
            else nodes.Length
        Some(Array.insertAt offset node nodes)

let private copy (n: CourseNode) id parent reading links prerequisites =
    CourseNode(id, parent, n.Kind, n.Title, reading, prerequisites, links, n.AssetIds, n.Activity, Paired = n.Paired)

let private shift parent start delta (nodes: CourseNode array) =
    nodes |> Array.map (fun n ->
        if n.ParentId = parent && n.Kind = NodeKind.Component && n.ReadingOrder >= start then
            copy n n.Id parent (n.ReadingOrder + delta) n.Links n.Prerequisites
        else n)

let change (nodes: CourseNode array) (edit: NodeEdit) =
    let find id = nodes |> Array.tryFind (fun n -> n.Id = id)
    match edit with
    | :? InsertNode as e ->
        let n = e.Node
        if (find n.Id).IsSome then None
        else place (shift n.ParentId n.ReadingOrder 1 nodes) n e.Position
    | :? EditNode as e ->
        match find e.Node.Id with
        | Some n when n.ParentId = e.Node.ParentId && n.Kind = e.Node.Kind ->
            Some(nodes |> Array.map (fun item -> if item.Id = n.Id then e.Node else item))
        | _ -> None
    | :? MoveNode as e ->
        match find e.Id with
        | None -> None
        | Some n ->
            let rest = nodes |> Array.filter (fun item -> item.Id <> e.Id)
            let moved = copy n n.Id e.ParentId e.Position n.Links n.Prerequisites
            let adjusted = rest |> shift n.ParentId (n.ReadingOrder + 1) -1 |> shift e.ParentId e.Position 1
            place adjusted moved e.Position
    | :? DeleteNode as e when (find e.Id).IsSome ->
        let n = (find e.Id).Value
        let removed = descendants nodes e.Id
        Some(nodes |> Array.filter (fun item -> not (removed.Contains item.Id)) |> shift n.ParentId (n.ReadingOrder + 1) -1)
    | :? DuplicateNode as e when (find e.Id).IsSome ->
        let original = (find e.Id).Value
        let ids = descendants nodes e.Id
        if not (ids.SetEquals e.Ids.Keys) || e.Ids.Values |> Seq.exists (fun id -> (find id).IsSome) then None
        else
            let map id = if ids.Contains id then e.Ids[id] else id
            let copies = nodes |> Array.filter (fun n -> ids.Contains n.Id) |> Array.map (fun n ->
                let order = if n.Id = e.Id && n.Kind = NodeKind.Component then n.ReadingOrder + 1 else n.ReadingOrder
                copy n (map n.Id) (map n.ParentId) order (Array.map map n.Links) (Array.map map n.Prerequisites))
            let offset = Array.findIndex (fun (n: CourseNode) -> n.Id = e.Id) nodes
            Some(nodes |> shift original.ParentId (original.ReadingOrder + 1) 1 |> Array.insertManyAt (offset+1) copies)
    | _ -> None
