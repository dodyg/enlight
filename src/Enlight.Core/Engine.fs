namespace Enlight.Core

open System
open Enlight.Contracts

module Engine =
    let CanAdvance (current: int64) (expected: int64) =
        current = expected && current >= 0L && current < Int64.MaxValue

    let Rename (state: Course) (command: RenameCourse) =
        if CanAdvance state.Revision command.ExpectedRevision && not (String.IsNullOrWhiteSpace command.Title) then
            Course(state.Id, state.Revision + 1L, command.Title.Trim())
        else
            state

    let private commit (state: CourseContent) nodes assets =
        let header = Course(state.Header.Id, state.Header.Revision + 1L, state.Header.Title)
        let next = CourseContent(header, nodes, assets, state.Assessment)
        if Tree.valid next then Decision(next, Rejection.None)
        else Decision(state, Rejection.InvalidTree)

    let Decide (state: CourseContent) (batch: EditBatch) =
        if state.Header.Id <> batch.ProjectId then Decision(state, Rejection.WrongProject)
        elif not (CanAdvance state.Header.Revision batch.ExpectedRevision) then Decision(state, Rejection.StaleRevision)
        elif batch.Changes.Length = 0 then Decision(state, Rejection.InvalidEdit)
        else
            let apply (nodes, assets: Asset array) (change: NodeEdit) =
                match change with
                | :? PutAsset as put ->
                    let item = put.Asset
                    let same (a: Asset) = a.Id = item.Id
                    if assets |> Array.exists (fun a -> a.Sha256 = item.Sha256 && not (same a)) then None
                    elif assets |> Array.exists same then
                        Some(nodes, assets |> Array.map (fun a -> if same a then item else a))
                    else Some(nodes, Array.append assets [|item|])
                | :? RemoveAsset as remove ->
                    let rest = assets |> Array.filter (fun a -> a.Id <> remove.Id)
                    if rest.Length = assets.Length then None else Some(nodes, rest)
                | :? RevertContent as revert -> Some(revert.Nodes, revert.Assets)
                | _ -> Tree.change nodes change |> Option.map (fun updated -> updated, assets)
            let result = batch.Changes |> Array.fold (fun acc change ->
                acc |> Option.bind (fun pair -> apply pair change)) (Some(state.Nodes, state.Assets))
            match result with
            | None -> Decision(state, Rejection.InvalidEdit)
            | Some(nodes, assets) -> commit state nodes assets

    let Undo (state: CourseContent) (before: CourseContent) (expected: int64) =
        if state.Header.Id <> before.Header.Id then Decision(state, Rejection.WrongProject)
        elif not (CanAdvance state.Header.Revision expected) then Decision(state, Rejection.StaleRevision)
        else commit state before.Nodes before.Assets
