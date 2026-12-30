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

    let private commit (state: CourseContent) nodes assets assessment =
        let header = Course(state.Header.Id, state.Header.Revision + 1L, state.Header.Title)
        let next = CourseContent(header, nodes, assets, assessment)
        if Tree.valid next then Decision(next, Rejection.None)
        else Decision(state, Rejection.InvalidTree)

    let private isQuestion (nodes: CourseNode array) id =
        nodes |> Array.exists (fun n ->
            n.Id = id && not (isNull n.Activity)
            && ((nonNull n.Activity).ModuleId = LearnerContract.QuizModule
                || (nonNull n.Activity).ModuleId = LearnerContract.MultipleResponseModule))

    // Draws take graded questions, each in one bank. A bank may hold fewer than it draws while it is being written.
    let private banked (assessment: Assessment) =
        match assessment.Draws with
        | null -> true
        | draws ->
            let taken = draws |> Array.collect (fun d -> d.Questions)
            (draws |> Array.map (fun d -> d.Topic) |> Array.distinct).Length = draws.Length
            && draws |> Array.forall (fun d -> d.Topic <> "" && d.Count >= 1 && d.Questions.Length > 0)
            && (Array.distinct taken).Length = taken.Length
            && taken |> Array.forall (fun id -> Array.contains id assessment.Questions)

    // An assessment always has something to grade, a pass mark that is a percentage and one to five submissions.
    let private sound nodes (assessment: Assessment | null) =
        match assessment with
        | null -> true
        | a ->
            a.Questions.Length > 0 && (Array.distinct a.Questions).Length = a.Questions.Length
            && a.Questions |> Array.forall (isQuestion nodes)
            && a.PassPercent >= 0 && a.PassPercent <= 100 && a.MaxSubmissions >= 1 && a.MaxSubmissions <= 5
            && banked a

    let Decide (state: CourseContent) (batch: EditBatch) =
        if state.Header.Id <> batch.ProjectId then Decision(state, Rejection.WrongProject)
        elif not (CanAdvance state.Header.Revision batch.ExpectedRevision) then Decision(state, Rejection.StaleRevision)
        elif batch.Changes.Length = 0 then Decision(state, Rejection.InvalidEdit)
        else
            let apply (nodes, assets: Asset array, assessment: Assessment | null) (change: NodeEdit) =
                let content nodes assets = Some(nodes, assets, assessment)
                match change with
                | :? PutAsset as put ->
                    let item = put.Asset
                    let same (a: Asset) = a.Id = item.Id
                    if assets |> Array.exists (fun a -> a.Sha256 = item.Sha256 && not (same a)) then None
                    elif assets |> Array.exists same then
                        content nodes (assets |> Array.map (fun a -> if same a then item else a))
                    else content nodes (Array.append assets [|item|])
                | :? RemoveAsset as remove ->
                    let rest = assets |> Array.filter (fun a -> a.Id <> remove.Id)
                    if rest.Length = assets.Length then None else content nodes rest
                | :? RevertContent as revert -> content revert.Nodes revert.Assets
                | :? SetAssessment as set ->
                    if sound nodes set.Assessment then Some(nodes, assets, set.Assessment) else None
                | _ -> Tree.change nodes change |> Option.bind (fun updated -> content updated assets)
            let result = batch.Changes |> Array.fold (fun acc change ->
                acc |> Option.bind (fun parts -> apply parts change)) (Some(state.Nodes, state.Assets, state.Assessment))
            match result with
            | None -> Decision(state, Rejection.InvalidEdit)
            | Some(nodes, assets, assessment) -> commit state nodes assets assessment

    let Undo (state: CourseContent) (before: CourseContent) (expected: int64) =
        if state.Header.Id <> before.Header.Id then Decision(state, Rejection.WrongProject)
        elif not (CanAdvance state.Header.Revision expected) then Decision(state, Rejection.StaleRevision)
        else commit state before.Nodes before.Assets before.Assessment
